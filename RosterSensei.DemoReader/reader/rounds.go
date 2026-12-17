package reader

import (
	"encoding/binary"
	"errors"

	"github.com/golang/snappy"
	msg "github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs/msg"
	"google.golang.org/protobuf/encoding/protowire"
	"google.golang.org/protobuf/proto"
)

// Round is what happened in one round, with sides given as indexes into Summary.Sides.
type Round struct {
	Number int `json:"number"`
	Winner int `json:"winner"`
	// The side that played CT this round.
	CtSide int `json:"ctSide"`
	// The side whose player died first after the freeze time, or null when nobody died.
	FirstDeathSide *int `json:"firstDeathSide"`
	// Who died first, and who killed them when that was an enemy. Empty when not known.
	FirstDeathSteamID  string `json:"firstDeathSteamId,omitempty"`
	OpeningKillSteamID string `json:"openingKillSteamId,omitempty"`
}

// Net message ids (EBaseGameEvents) of the game event list and of one game event.
const (
	msgGameEventList = 205
	msgGameEvent     = 207
	cmdSignonPacket  = 8
)

// Team numbers in the game.
const (
	teamT  = 2
	teamCT = 3
)

type eventKind uint8

const (
	evNewMatch eventKind = iota + 1
	evRoundStart
	evFreezeEnd
	evDeath
	evBombPlanted
	evBombExploded
	evBombDefused
	evRoundOver
	evMatchOver
	evTeam
	evConnect
	evDisconnect
)

// Only the events the round log needs, in the order they happened.
type gameEvent struct {
	kind     eventKind
	slot     int // userid
	attacker int
	team     int
	oldTeam  int
	xuid     uint64
}

type eventDesc struct {
	kind eventKind
	keys map[string]int
}

// CS2 demos have no round_end event; the winner is worked out from kills and the bomb.
var wantedEvents = map[string]eventKind{
	"begin_new_match":        evNewMatch,
	"round_prestart":         evRoundStart,
	"round_freeze_end":       evFreezeEnd,
	"player_death":           evDeath,
	"bomb_planted":           evBombPlanted,
	"bomb_exploded":          evBombExploded,
	"bomb_defused":           evBombDefused,
	"round_officially_ended": evRoundOver,
	"cs_win_panel_match":     evMatchOver,
	"player_team":            evTeam,
	"player_connect":         evConnect,
	"player_disconnect":      evDisconnect,
}

// Slot is one player slot as it is at the end of the demo.
type Slot struct {
	SteamID uint64
	Team    int
}

// RoundScanner collects the game events of a demo as it streams through, to tell who died first in
// each round and who won it. It reads only the game event messages; the entity updates, which are
// most of the work of a full parse, are skipped. Who a userid is and which team they're on comes from
// the connect and team events, with the end-of-demo state filling in what happened before the
// recording started.
type RoundScanner struct {
	header   int
	frameHdr []byte
	cmd      uint64
	left     int64
	body     []byte
	decoded  []byte
	keepBody bool

	descs  map[int32]eventDesc
	events []gameEvent
	err    error
}

func NewRoundScanner() *RoundScanner {
	return &RoundScanner{}
}

// Write takes the next bytes of the unpacked demo. It never fails: a demo the scanner can't follow
// just has no round log.
func (s *RoundScanner) Write(p []byte) (int, error) {
	n := len(p)
	if s.err != nil {
		return n, nil
	}
	if s.header < demoHeaderBytes {
		take := min(demoHeaderBytes-s.header, len(p))
		s.header += take
		p = p[take:]
	}
	for len(p) > 0 {
		if s.left > 0 {
			take := int(min(s.left, int64(len(p))))
			if s.keepBody {
				s.body = append(s.body, p[:take]...)
			}
			s.left -= int64(take)
			p = p[take:]
			if s.left == 0 && s.keepBody {
				s.frame()
			}
			continue
		}

		s.frameHdr = append(s.frameHdr, p[0])
		p = p[1:]
		cmd, size, ok, err := parseFrameHeader(s.frameHdr)
		if err != nil {
			s.err = err
			return n, nil
		}
		if !ok {
			continue
		}
		s.frameHdr = s.frameHdr[:0]
		s.cmd = cmd
		s.left = size
		base := cmd &^ cmdCompressed
		s.keepBody = base == cmdPacket || base == cmdSignonPacket || base == cmdFullPacket
		s.body = s.body[:0]
		if s.keepBody && size == 0 {
			s.frame()
		}
	}
	return n, nil
}

func (s *RoundScanner) frame() {
	body := s.body
	if s.cmd&cmdCompressed != 0 {
		n, err := snappy.DecodedLen(body)
		if err != nil {
			s.err = err
			return
		}
		if cap(s.decoded) < n {
			s.decoded = make([]byte, n)
		}
		if body, err = snappy.Decode(s.decoded[:n], body); err != nil {
			s.err = err
			return
		}
	}

	// CDemoFullPacket holds a CDemoPacket in field 2; CDemoPacket holds the packet in field 3. Read
	// by hand so the packet isn't copied.
	if s.cmd&^cmdCompressed == cmdFullPacket {
		body = bytesField(body, 2)
	}
	if err := s.packet(bytesField(body, 3)); err != nil {
		s.err = err
	}
}

// bytesField returns the last bytes field num of a protobuf message, or nil.
func bytesField(b []byte, num protowire.Number) []byte {
	var out []byte
	for len(b) > 0 {
		n, typ, l := protowire.ConsumeTag(b)
		if l < 0 {
			return nil
		}
		b = b[l:]
		if n == num && typ == protowire.BytesType {
			v, l := protowire.ConsumeBytes(b)
			if l < 0 {
				return nil
			}
			out, b = v, b[l:]
			continue
		}
		l = protowire.ConsumeFieldValue(n, typ, b)
		if l < 0 {
			return nil
		}
		b = b[l:]
	}
	return out
}

var errBadPacket = errors.New("a packet in the demo is cut off")

// A packet is a bit stream of messages: a type (ubitvar), a size (varint) and that many bytes, none
// of them aligned to bytes.
func (s *RoundScanner) packet(b []byte) error {
	r := bitReader{b: b}
	for len(b)*8-r.pos > 7 {
		t := r.ubitvar()
		size := r.varint()
		if r.pos+int(size)*8 > len(b)*8 {
			return errBadPacket
		}
		switch t {
		case msgGameEventList:
			var list msg.CMsgSource1LegacyGameEventList
			if err := proto.Unmarshal(r.bytes(int(size)), &list); err != nil {
				return err
			}
			s.readEventList(&list)
		case msgGameEvent:
			if s.descs == nil {
				r.pos += int(size) * 8
				continue
			}
			var ev msg.CMsgSource1LegacyGameEvent
			if err := proto.Unmarshal(r.bytes(int(size)), &ev); err != nil {
				return err
			}
			s.readEvent(&ev)
		default:
			r.pos += int(size) * 8
		}
	}
	return nil
}

func (s *RoundScanner) readEventList(list *msg.CMsgSource1LegacyGameEventList) {
	s.descs = map[int32]eventDesc{}
	for _, d := range list.GetDescriptors() {
		kind, ok := wantedEvents[d.GetName()]
		if !ok {
			continue
		}
		keys := map[string]int{}
		for i, k := range d.GetKeys() {
			keys[k.GetName()] = i
		}
		s.descs[d.GetEventid()] = eventDesc{kind, keys}
	}
}

func (s *RoundScanner) readEvent(ev *msg.CMsgSource1LegacyGameEvent) {
	desc, ok := s.descs[ev.GetEventid()]
	if !ok {
		return
	}
	value := func(name string) int64 {
		i, ok := desc.keys[name]
		if !ok || i >= len(ev.GetKeys()) {
			return -1
		}
		k := ev.GetKeys()[i]
		switch k.GetType() {
		case 3, 8:
			return int64(k.GetValLong())
		case 4, 9:
			return int64(k.GetValShort())
		case 5:
			return int64(k.GetValByte())
		case 6:
			if k.GetValBool() {
				return 1
			}
			return 0
		case 7:
			return int64(k.GetValUint64())
		}
		return -1
	}

	e := gameEvent{kind: desc.kind, slot: -1, attacker: -1}
	switch desc.kind {
	case evDeath:
		e.slot = int(value("userid"))
		e.attacker = int(value("attacker"))
	case evTeam:
		e.slot = int(value("userid"))
		e.team = int(value("team"))
		e.oldTeam = int(value("oldteam"))
	case evConnect, evDisconnect:
		e.slot = int(value("userid"))
		e.xuid = uint64(value("xuid"))
	}
	s.events = append(s.events, e)
}

// Rounds works out the round log for summary, given every player slot as it is at the end of the
// demo. It returns nil when the rounds it finds don't add up to the final score and both halves, e.g.
// after a backup restore went back to an earlier round, so a wrong log is never saved.
func (s *RoundScanner) Rounds(summary *Summary, final map[int]Slot) []Round {
	if s == nil || s.err != nil || s.descs == nil || len(summary.Sides) != 2 {
		return nil
	}

	sideOf := map[uint64]int{}
	coaches := map[uint64]bool{}
	for i, side := range summary.Sides {
		for _, p := range side.Players {
			if id, err := parseSteamID(p.SteamID); err == nil {
				sideOf[id] = i
			}
		}
		for _, c := range side.Coaches {
			if id, err := parseSteamID(c.SteamID); err == nil {
				coaches[id] = true
			}
		}
	}

	events := s.events
	// Warmup and anything before the match went live don't count.
	for i := len(events) - 1; i >= 0; i-- {
		if events[i].kind == evNewMatch {
			events = events[i+1:]
			break
		}
	}
	for i, e := range events {
		if e.kind == evMatchOver {
			events = events[:i]
			break
		}
	}

	h := newSlotHistory(events, final)

	// The side playing CT at event i: the side most of whose players are on CT then.
	ctSideAt := func(i int) int {
		var votes [2][2]int
		for slot, id := range h.ids[i] {
			side, ok := sideOf[id]
			if !ok {
				continue
			}
			switch h.teams[i][slot] {
			case teamCT:
				votes[side][1]++
			case teamT:
				votes[side][0]++
			}
		}
		if votes[0][1]+votes[1][0] >= votes[0][0]+votes[1][1] {
			return 0
		}
		return 1
	}
	// Which side a slot's player was on, and their Steam ID when they're on the scoreboard (0 for
	// someone who left before the end).
	sideAt := func(i, slot, ctSide int) (int, uint64, bool) {
		id := h.ids[i][slot]
		if side, ok := sideOf[id]; ok {
			return side, id, true
		}
		side, ok := teamSide(h.teams[i][slot], ctSide)
		return side, 0, ok
	}

	var rounds []Round
	from := 0
	for i := 0; i <= len(events); i++ {
		if i < len(events) && events[i].kind != evRoundOver {
			continue
		}
		if round, ok := s.round(events, from, i, h, coaches, ctSideAt, sideAt); ok {
			round.Number = len(rounds) + 1
			rounds = append(rounds, round)
		}
		from = i + 1
	}

	if len(rounds) == summary.Rounds && addsUp(rounds, summary) {
		return rounds
	}
	// A demo that stops during a round has that round's start at the end.
	if len(rounds) == summary.Rounds+1 && addsUp(rounds[:summary.Rounds], summary) {
		return rounds[:summary.Rounds]
	}
	return nil
}

// round reads one round from events[from:to]. ok is false for a stretch that isn't a played round:
// nothing happened in it, or everyone on both teams died at once, which is what a backup restore does.
func (s *RoundScanner) round(events []gameEvent, from, to int, h *slotHistory, coaches map[uint64]bool,
	ctSideAt func(int) int, sideAt func(i, slot, ctSide int) (int, uint64, bool)) (Round, bool) {
	live := from
	for i := from; i < to; i++ {
		if events[i].kind == evRoundStart {
			live = i
		}
	}
	for i := live; i < to; i++ {
		if events[i].kind == evFreezeEnd {
			live = i
		}
	}

	ct := ctSideAt(live)
	alive := map[int]int{} // slot -> team, for everyone playing this round
	for slot, team := range h.teams[live] {
		if (team == teamT || team == teamCT) && !coaches[h.ids[live][slot]] {
			alive[slot] = team
		}
	}
	if len(alive) == 0 {
		return Round{}, false
	}

	round := Round{CtSide: ct}
	planted, exploded, defused := false, false, false
	any := false
	for i := live; i < to; i++ {
		e := events[i]
		switch e.kind {
		case evBombPlanted:
			planted, any = true, true
		case evBombExploded:
			exploded, any = true, true
		case evBombDefused:
			defused, any = true, true
		case evDeath:
			any = true
			delete(alive, e.slot)
			if round.FirstDeathSide != nil || events[live].kind != evFreezeEnd {
				continue
			}
			side, victim, ok := sideAt(i, e.slot, ct)
			if !ok {
				continue
			}
			round.FirstDeathSide = &side
			if victim != 0 {
				round.FirstDeathSteamID = formatSteamID(victim)
			}
			if e.attacker >= 0 && e.attacker != e.slot {
				if killerSide, killer, ok := sideAt(i, e.attacker, ct); ok && killerSide != side && killer != 0 {
					round.OpeningKillSteamID = formatSteamID(killer)
				}
			}
		}
	}

	var left [4]int
	for _, team := range alive {
		left[team]++
	}
	tDead, ctDead := left[teamT] == 0, left[teamCT] == 0
	if !any || (tDead && ctDead && !exploded) {
		return Round{}, false
	}

	tWon := false
	switch {
	case exploded:
		tWon = true
	case defused:
		tWon = false
	case ctDead:
		tWon = true
	case tDead && !planted:
		tWon = false
	case planted:
		// Planted, then neither blown up, defused nor everyone dead: the demo doesn't say.
		return Round{}, false
	default:
		// Time ran out.
		tWon = false
	}
	if tWon {
		round.Winner = 1 - ct
	} else {
		round.Winner = ct
	}
	return round, true
}

// addsUp checks the rounds against the final score of each side and of each regulation half.
func addsUp(rounds []Round, summary *Summary) bool {
	var wins, firstHalf, secondHalf [2]int
	half := summary.Sides[0].FirstHalf + summary.Sides[1].FirstHalf
	regulation := half + summary.Sides[0].SecondHalf + summary.Sides[1].SecondHalf
	for i, r := range rounds {
		wins[r.Winner]++
		switch {
		case i < half:
			firstHalf[r.Winner]++
		case i < regulation:
			secondHalf[r.Winner]++
		}
	}
	for side := range 2 {
		if wins[side] != summary.Sides[side].Score || firstHalf[side] != summary.Sides[side].FirstHalf ||
			secondHalf[side] != summary.Sides[side].SecondHalf {
			return false
		}
	}
	return true
}

// slotHistory says who was in each player slot and on which team at each event. The last connect
// before an event says who; otherwise the next disconnect or team change after it says what it was,
// and failing that, the state at the end of the demo.
type slotHistory struct {
	ids   []map[int]uint64
	teams []map[int]int
}

func newSlotHistory(events []gameEvent, final map[int]Slot) *slotHistory {
	h := &slotHistory{ids: make([]map[int]uint64, len(events)+1), teams: make([]map[int]int, len(events)+1)}
	ids := map[int]uint64{}
	teams := map[int]int{}
	for slot, info := range final {
		ids[slot] = info.SteamID
		teams[slot] = info.Team
	}
	h.ids[len(events)], h.teams[len(events)] = cloneMap(ids), cloneMap(teams)
	// Walks back from the end, undoing each change. The maps are shared between events with no
	// change in between, and never written after being stored.
	for i := len(events) - 1; i >= 0; i-- {
		e := events[i]
		switch e.kind {
		case evTeam:
			teams[e.slot] = e.oldTeam
		case evDisconnect:
			ids[e.slot] = e.xuid
		case evConnect:
			// Before connecting, the slot was empty or held someone who left.
			delete(ids, e.slot)
			delete(teams, e.slot)
		default:
			h.ids[i], h.teams[i] = h.ids[i+1], h.teams[i+1]
			continue
		}
		h.ids[i], h.teams[i] = cloneMap(ids), cloneMap(teams)
	}
	return h
}

func teamSide(team, ctSide int) (int, bool) {
	switch team {
	case teamCT:
		return ctSide, true
	case teamT:
		return 1 - ctSide, true
	}
	return 0, false
}

func cloneMap[K comparable, V any](m map[K]V) map[K]V {
	out := make(map[K]V, len(m))
	for k, v := range m {
		out[k] = v
	}
	return out
}

// Reads bits lowest first, the way the game writes them.
type bitReader struct {
	b   []byte
	pos int
}

// bits reads up to 32 bits. Past the end it reads zeros.
func (r *bitReader) bits(n int) uint32 {
	idx := r.pos >> 3
	var word uint64
	if idx+8 <= len(r.b) {
		word = binary.LittleEndian.Uint64(r.b[idx:])
	} else {
		for i := 0; idx+i < len(r.b) && i < 8; i++ {
			word |= uint64(r.b[idx+i]) << (8 * i)
		}
	}
	v := uint32(word>>(r.pos&7)) & uint32(1<<n-1)
	r.pos += n
	return v
}

func (r *bitReader) ubitvar() uint32 {
	v := r.bits(6)
	switch v & 0x30 {
	case 16:
		v = (v & 15) | r.bits(4)<<4
	case 32:
		v = (v & 15) | r.bits(8)<<4
	case 48:
		v = (v & 15) | r.bits(28)<<4
	}
	return v
}

func (r *bitReader) varint() uint32 {
	var x uint32
	for s := 0; s < 35; s += 7 {
		b := r.bits(8)
		x |= (b & 0x7f) << s
		if b&0x80 == 0 {
			break
		}
	}
	return x
}

func (r *bitReader) bytes(n int) []byte {
	out := make([]byte, n)
	if r.pos&7 == 0 {
		copy(out, r.b[r.pos>>3:])
		r.pos += n * 8
		return out
	}
	for i := range out {
		out[i] = byte(r.bits(8))
	}
	return out
}
