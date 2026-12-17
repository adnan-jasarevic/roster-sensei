package reader

import (
	"bytes"
	"errors"
	"io"
	"os"
	"reflect"
	"strconv"
	"testing"
)

func varint(x uint64) []byte {
	var b []byte
	for x >= 0x80 {
		b = append(b, byte(x)|0x80)
		x >>= 7
	}
	return append(b, byte(x))
}

func frame(cmd uint64, body string) []byte {
	b := append(varint(cmd), varint(1)...)
	b = append(b, varint(uint64(len(body)))...)
	return append(b, body...)
}

func demo(frames ...[]byte) []byte {
	out := []byte(demoMagic + "\x01\x02\x03\x04\x05\x06\x07\x08")
	for _, f := range frames {
		out = append(out, f...)
	}
	return out
}

// Feeds b in pieces of every size from 1 byte up, so frame headers and bodies get split everywhere.
func trimInPieces(t *testing.T, b []byte, piece int) []byte {
	t.Helper()
	tr := NewTrimmer()
	for len(b) > 0 {
		n := min(piece, len(b))
		if _, err := tr.Write(b[:n]); err != nil {
			t.Fatal(err)
		}
		b = b[n:]
	}
	out, err := tr.Bytes()
	if err != nil {
		t.Fatal(err)
	}
	return out
}

func TestTrimmerKeepsStartAndFramesFromLastFullPacket(t *testing.T) {
	header := frame(1, "header")
	signon := frame(8, "signon")
	compressedSignon := frame(4|cmdCompressed, "tables")
	big := string(bytes.Repeat([]byte("x"), 300))
	in := demo(header, signon, compressedSignon,
		frame(cmdPacket, "p1"), frame(cmdFullPacket, "full1"), frame(cmdPacket, big),
		frame(cmdFullPacket|cmdCompressed, "full2"), frame(cmdPacket, "p3"), frame(0, ""))
	want := demo(header, signon, compressedSignon,
		frame(cmdFullPacket|cmdCompressed, "full2"), frame(cmdPacket, "p3"), frame(0, ""))

	for piece := 1; piece <= len(in); piece++ {
		if got := trimInPieces(t, in, piece); !bytes.Equal(got, want) {
			t.Fatalf("piece %d: got %q, want %q", piece, got, want)
		}
	}
}

func TestTrimmerKeepsACutOffLastFrame(t *testing.T) {
	in := demo(frame(1, "header"), frame(cmdFullPacket, "full"), frame(cmdPacket, "packet"))
	in = in[:len(in)-3]
	if got := trimInPieces(t, in, 5); !bytes.Equal(got, in) {
		t.Fatalf("got %q, want %q", got, in)
	}
}

func TestTrimmerRejectsOtherFiles(t *testing.T) {
	for name, tc := range map[string]struct {
		in   []byte
		want error
	}{
		"csgo":  {[]byte("HL2DEMO\x00 and more bytes"), ErrCSGODemo},
		"text":  {[]byte("hello, this is not a demo"), ErrNotCS2Demo},
		"short": {[]byte("PBD"), ErrNotCS2Demo},
	} {
		tr := NewTrimmer()
		_, err := tr.Write(tc.in)
		if err == nil {
			_, err = tr.Bytes()
		}
		if !errors.Is(err, tc.want) {
			t.Errorf("%s: got %v, want %v", name, err, tc.want)
		}
	}
}

func TestTrimmerGivesUpWithoutFullPackets(t *testing.T) {
	tr := NewTrimmer()
	tr.Write(demo(frame(1, "header")))
	body := bytes.Repeat([]byte("x"), 1<<20)
	packet := frame(cmdPacket, string(body))
	var err error
	for i := 0; i < 300 && err == nil; i++ {
		_, err = tr.Write(packet)
	}
	if !errors.Is(err, ErrNoFullPackets) {
		t.Fatalf("got %v", err)
	}
}

// With DEMO set to a CS2 demo, checks that the trimmed demo reads exactly like the whole one, also when
// the demo ends early at different points in the match (DEMO_CUTS of them).
func TestTrimmedDemoReadsLikeTheWholeDemo(t *testing.T) {
	path := os.Getenv("DEMO")
	if path == "" {
		t.Skip("set DEMO to a CS2 demo file")
	}
	data, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	cuts := 6
	if v, err := strconv.Atoi(os.Getenv("DEMO_CUTS")); err == nil {
		cuts = v
	}
	for i := cuts; i >= 1; i-- {
		in := data[:int64(len(data))*int64(i)/int64(cuts)]
		whole, wholePatch, wholeErr := Parse(bytes.NewReader(in))

		tr := NewTrimmer()
		if _, err := io.Copy(tr, bytes.NewReader(in)); err != nil {
			t.Fatal(err)
		}
		trimmed, err := tr.Bytes()
		if err != nil {
			t.Fatal(err)
		}
		got, gotPatch, gotErr := ParseTrimmed(trimmed)
		if errors.Is(gotErr, ErrNeedsWholeDemo) {
			t.Logf("cut %d/%d: needs the whole demo (%d rounds)", i, cuts, whole.Rounds)
			continue
		}

		if (wholeErr == nil) != (gotErr == nil) || wholePatch != gotPatch || !reflect.DeepEqual(whole, got) {
			t.Errorf("cut %d/%d: whole %+v (%v), trimmed %+v (%v)", i, cuts, whole, wholeErr, got, gotErr)
			continue
		}
		if whole != nil {
			t.Logf("cut %d/%d: %d rounds, %d-%d, trimmed to %d of %d bytes", i, cuts, whole.Rounds,
				whole.Sides[0].Score, whole.Sides[1].Score, len(trimmed), len(in))
		}
	}
}
