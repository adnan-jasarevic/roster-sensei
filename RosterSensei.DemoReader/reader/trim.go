package reader

import (
	"errors"
	"strings"
)

// Every CS2 demo starts with this, followed by two 4-byte offsets.
const (
	demoMagic       = "PBDEMS2\x00"
	demoHeaderBytes = 16
)

// Frame commands (EDemoCommands). The compressed flag is or-ed into the command.
const (
	cmdPacket     = 7
	cmdFullPacket = 13
	cmdCompressed = 64
)

// MaxDemoBytes caps the unpacked demo. A real one can't come close; anything larger is a broken or
// hostile archive.
const MaxDemoBytes = 3 << 30

// Without a full snapshot every frame after the first packet has to be kept. A GOTV demo has one about
// every minute; if none turns up in this much data, the demo is read the slow way instead.
const maxBytesWithoutSnapshot = 256 << 20

var (
	ErrNotCS2Demo    = errors.New("this isn't a CS2 demo (.dem), or a .gz, .bz2 or .zip holding one")
	ErrCSGODemo      = errors.New("this is a CS:GO demo; only CS2 demos can be imported")
	ErrTooBig        = errors.New("the unpacked demo is too big")
	ErrNoFullPackets = errors.New("the demo has no full snapshots")
)

// Trimmer cuts a demo down to what the end-of-match scoreboard needs, as the demo streams through it.
//
// The scoreboard only depends on the state at the end. GOTV writes the whole game state (a full packet)
// about once a minute, so the start of the demo (header, class tables, sign-on) plus everything from the
// last full packet on reads exactly like the whole demo for that purpose, at a tiny fraction of the work.
// Write keeps the start and the frames since the latest full packet; Bytes returns them as a demo.
type Trimmer struct {
	start    []byte // header and sign-on, up to the first packet
	tail     []byte // frames from the latest full packet on
	inStart  bool
	sawFull  bool
	total    int64
	frameHdr []byte // frame header bytes not complete yet
	left     int64  // body bytes of the current frame still to come
	toTail   bool   // the current frame belongs to tail, not start
}

func NewTrimmer() *Trimmer {
	return &Trimmer{inStart: true}
}

// Write takes the next bytes of the unpacked demo. It never keeps p.
func (t *Trimmer) Write(p []byte) (int, error) {
	n := len(p)
	t.total += int64(n)
	if t.total > MaxDemoBytes {
		return 0, ErrTooBig
	}

	if len(t.start) < demoHeaderBytes {
		take := min(demoHeaderBytes-len(t.start), len(p))
		t.start = append(t.start, p[:take]...)
		p = p[take:]
		if err := checkMagic(t.start); err != nil {
			return 0, err
		}
	}

	for len(p) > 0 {
		if t.left > 0 {
			take := int(min(t.left, int64(len(p))))
			t.keep(p[:take])
			t.left -= int64(take)
			p = p[take:]
			continue
		}

		// A frame header is three varints: command, tick, body size.
		t.frameHdr = append(t.frameHdr, p[0])
		p = p[1:]
		cmd, size, ok, err := parseFrameHeader(t.frameHdr)
		if err != nil {
			return 0, err
		}
		if !ok {
			continue
		}
		t.startFrame(cmd &^ cmdCompressed)
		t.keep(t.frameHdr)
		t.frameHdr = t.frameHdr[:0]
		t.left = size

		if !t.sawFull && len(t.tail) > maxBytesWithoutSnapshot {
			return 0, ErrNoFullPackets
		}
	}
	return n, nil
}

func (t *Trimmer) startFrame(cmd uint64) {
	if t.inStart && (cmd == cmdPacket || cmd == cmdFullPacket) {
		t.inStart = false
	}
	if t.inStart {
		return
	}
	t.toTail = true
	if cmd == cmdFullPacket {
		// Everything before it is covered by this snapshot. The buffer is reused, so its size stays
		// at about one minute of demo.
		t.tail = t.tail[:0]
		t.sawFull = true
	}
}

func (t *Trimmer) keep(b []byte) {
	if t.toTail {
		t.tail = append(t.tail, b...)
	} else {
		t.start = append(t.start, b...)
	}
}

// Bytes returns the trimmed demo. A frame cut off at the end of the file stays cut off, the same as in
// the original, and the parser treats it the same way.
func (t *Trimmer) Bytes() ([]byte, error) {
	if len(t.start) < demoHeaderBytes {
		if err := checkMagic(t.start); err != nil {
			return nil, err
		}
		return nil, ErrNotCS2Demo
	}
	out := make([]byte, 0, len(t.start)+len(t.frameHdr)+len(t.tail))
	out = append(out, t.start...)
	out = append(out, t.tail...)
	return append(out, t.frameHdr...), nil
}

// Size is how many bytes of unpacked demo went through Write.
func (t *Trimmer) Size() int64 { return t.total }

// checkMagic fails as soon as the bytes seen so far can't be the start of a CS2 demo.
func checkMagic(b []byte) error {
	n := min(len(b), len(demoMagic))
	if string(b[:n]) == demoMagic[:n] {
		return nil
	}
	if strings.HasPrefix(string(b), "HL2DEMO") {
		return ErrCSGODemo
	}
	return ErrNotCS2Demo
}

// parseFrameHeader reads command and body size from b, or reports that more bytes are needed.
func parseFrameHeader(b []byte) (cmd uint64, size int64, ok bool, err error) {
	var values [3]uint64
	i := 0
	for v := range values {
		var x uint64
		var shift uint
		for {
			if i >= len(b) {
				return 0, 0, false, nil
			}
			c := b[i]
			i++
			if shift >= 35 {
				return 0, 0, false, ErrNotCS2Demo
			}
			x |= uint64(c&0x7f) << shift
			if c < 0x80 {
				break
			}
			shift += 7
		}
		values[v] = x
	}
	if values[2] > MaxDemoBytes {
		return 0, 0, false, ErrNotCS2Demo
	}
	return values[0], int64(values[2]), true, nil
}
