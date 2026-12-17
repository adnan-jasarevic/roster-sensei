package reader

import (
	"bufio"
	"os"
	"reflect"
	"strconv"
	"testing"

	"github.com/golang/snappy"
	demoinfocs "github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs"
	common "github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs/common"
	"github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs/events"
	msg "github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs/msg"
	"google.golang.org/protobuf/encoding/protowire"
	"google.golang.org/protobuf/proto"
)

// Writes bits lowest first, like the game.
type bitWriter struct {
	b   []byte
	pos int
}

func (w *bitWriter) bits(v uint32, n int) {
	for i := 0; i < n; i++ {
		if w.pos>>3 >= len(w.b) {
			w.b = append(w.b, 0)
		}
		w.b[w.pos>>3] |= byte(v>>i&1) << (w.pos & 7)
		w.pos++
	}
}

func (w *bitWriter) message(t uint32, body []byte) {
	// ubitvar: 4 low bits, then 2 bits saying how many more follow.
	switch {
	case t < 16:
		w.bits(t, 6)
	case t < 1<<8:
		w.bits(t&15|16, 6)
		w.bits(t>>4, 4)
	default:
		w.bits(t&15|32, 6)
		w.bits(t>>4, 8)
	}
	for size := uint32(len(body)); ; {
		if size < 0x80 {
			w.bits(size, 8)
			break
		}
		w.bits(size&0x7f|0x80, 8)
		size >>= 7
	}
	for _, c := range body {
		w.bits(uint32(c), 8)
	}
}

func eventList() []byte {
	key := func(name string) *msg.CMsgSource1LegacyGameEventListKeyT {
		return &msg.CMsgSource1LegacyGameEventListKeyT{Name: proto.String(name)}
	}
	list := &msg.CMsgSource1LegacyGameEventList{Descriptors: []*msg.CMsgSource1LegacyGameEventListDescriptorT{
		{Eventid: proto.Int32(1), Name: proto.String("round_freeze_end")},
		{Eventid: proto.Int32(2), Name: proto.String("player_death"), Keys: []*msg.CMsgSource1LegacyGameEventListKeyT{key("userid"), key("weapon"), key("attacker")}},
		{Eventid: proto.Int32(3), Name: proto.String("item_pickup"), Keys: []*msg.CMsgSource1LegacyGameEventListKeyT{key("userid")}},
	}}
	b, _ := proto.Marshal(list)
	return b
}

func death(victim, attacker int32) []byte {
	b, _ := proto.Marshal(&msg.CMsgSource1LegacyGameEvent{Eventid: proto.Int32(2), Keys: []*msg.CMsgSource1LegacyGameEventKeyT{
		{Type: proto.Int32(9), ValShort: proto.Int32(victim)},
		{Type: proto.Int32(1), ValString: proto.String("ak47")},
		{Type: proto.Int32(9), ValShort: proto.Int32(attacker)},
	}})
	return b
}

func packetFrame(cmd uint64, data []byte, compress, full bool) []byte {
	body := protowire.AppendBytes(protowire.AppendTag(nil, 3, protowire.BytesType), data)
	if full {
		body = protowire.AppendBytes(protowire.AppendTag(nil, 2, protowire.BytesType), body)
	}
	if compress {
		body = snappy.Encode(nil, body)
		cmd |= cmdCompressed
	}
	return frame(cmd, string(body))
}

func TestRoundScannerReadsGameEventsFromPackets(t *testing.T) {
	var signon bitWriter
	signon.message(4, []byte("tick"))
	signon.message(msgGameEventList, eventList())

	var packet bitWriter
	packet.message(55, make([]byte, 300)) // entities, skipped
	packet.message(msgGameEvent, death(3, 7))
	ignored, _ := proto.Marshal(&msg.CMsgSource1LegacyGameEvent{Eventid: proto.Int32(3)})
	packet.message(msgGameEvent, ignored)

	var full bitWriter
	freeze, _ := proto.Marshal(&msg.CMsgSource1LegacyGameEvent{Eventid: proto.Int32(1)})
	full.message(msgGameEvent, freeze)

	in := demo(frame(1, "header"), packetFrame(cmdSignonPacket, signon.b, false, false),
		packetFrame(cmdPacket, packet.b, true, false), packetFrame(cmdFullPacket, full.b, true, true),
		frame(cmdPacket, ""), frame(0, ""))
	want := []gameEvent{{kind: evDeath, slot: 3, attacker: 7}, {kind: evFreezeEnd, slot: -1, attacker: -1}}

	for piece := 1; piece <= len(in); piece += 7 {
		s := NewRoundScanner()
		for b := in; len(b) > 0; {
			n := min(piece, len(b))
			s.Write(b[:n])
			b = b[n:]
		}
		if s.err != nil {
			t.Fatalf("piece %d: %v", piece, s.err)
		}
		if !reflect.DeepEqual(s.events, want) {
			t.Fatalf("piece %d: got %+v", piece, s.events)
		}
	}
}

func TestRoundScannerStopsOnABrokenPacket(t *testing.T) {
	var packet bitWriter
	packet.message(msgGameEventList, eventList())
	cut := packet.b[:len(packet.b)-10]
	s := NewRoundScanner()
	s.Write(demo(packetFrame(cmdPacket, cut, false, false)))
	if s.err == nil {
		t.Fatal("expected an error")
	}
	if s.Rounds(&Summary{Sides: make([]Side, 2)}, nil) != nil {
		t.Fatal("expected no round log")
	}
}

// A 2v2 match: Alice and Bob (side 0) against Carl and Dave (side 1), with a coach on side 1.
const (
	alice = 76561190000000001 + iota
	bob
	carl
	dave
	coach
)

func sid(id uint64) string { return strconv.FormatUint(id, 10) }

func twoVsTwo(scores [2][3]int, rounds int) *Summary {
	side := func(i int, players []uint64) Side {
		s := Side{Score: scores[i][0], FirstHalf: scores[i][1], SecondHalf: scores[i][2]}
		for _, p := range players {
			s.Players = append(s.Players, Player{SteamID: sid(p)})
		}
		return s
	}
	sides := []Side{side(0, []uint64{alice, bob}), side(1, []uint64{carl, dave})}
	sides[1].Coaches = []Coach{{SteamID: sid(coach)}}
	return &Summary{Rounds: rounds, Sides: sides}
}

// Slots: Alice 0, Bob 1, Carl 2, Dave 3, coach 4. At the end side 0 is on T, side 1 on CT.
func finalSlots() map[int]Slot {
	return map[int]Slot{0: {alice, teamT}, 1: {bob, teamT}, 2: {carl, teamCT}, 3: {dave, teamCT}, 4: {coach, teamCT}}
}

func swapSides() []gameEvent {
	var out []gameEvent
	for slot, team := range map[int]int{0: teamCT, 1: teamCT, 2: teamT, 3: teamT, 4: teamT} {
		other := teamT + teamCT - team
		out = append(out, gameEvent{kind: evTeam, slot: slot, team: other, oldTeam: team})
	}
	return out
}

func scan(events ...[]gameEvent) *RoundScanner {
	s := &RoundScanner{descs: map[int32]eventDesc{}}
	for _, e := range events {
		s.events = append(s.events, e...)
	}
	return s
}

func ev(kind eventKind) gameEvent { return gameEvent{kind: kind, slot: -1, attacker: -1} }

func kill(victim, attacker int) gameEvent {
	return gameEvent{kind: evDeath, slot: victim, attacker: attacker}
}

func intp(v int) *int { return &v }

func TestRoundsFollowsSidesKillsAndTheBomb(t *testing.T) {
	s := scan(
		// Warmup doesn't count.
		[]gameEvent{ev(evFreezeEnd), kill(2, 0), ev(evNewMatch)},
		// Round 1, side 0 on CT: the coach dying in freeze time is ignored; Alice opens, Carl and
		// Dave trade both CTs, and the bomb goes off.
		[]gameEvent{kill(4, 4), ev(evFreezeEnd), kill(2, 0), ev(evBombPlanted), kill(0, 3), kill(1, 3), ev(evBombExploded), ev(evRoundOver)},
		// Round 2: Bob kills his teammate first (no opening kill), CT win on time.
		[]gameEvent{ev(evRoundStart), ev(evFreezeEnd), kill(0, 1), ev(evRoundOver)},
		swapSides(),
		// Round 3, side 0 on T now: Carl dies to the world first, side 1 then loses both.
		[]gameEvent{ev(evRoundStart), ev(evFreezeEnd), kill(2, -1), kill(3, 0), ev(evRoundOver)},
		// A backup restore: everyone dies at once, and the round is played again.
		[]gameEvent{ev(evRoundStart), ev(evFreezeEnd), kill(0, 0), kill(1, 1), kill(2, 2), kill(3, 3), ev(evRoundOver)},
		// Round 4: Dave opens on Bob; the bomb is defused.
		[]gameEvent{ev(evRoundStart), ev(evFreezeEnd), kill(1, 3), ev(evBombPlanted), ev(evBombDefused), ev(evMatchOver), kill(0, 2)},
	)
	got := s.Rounds(twoVsTwo([2][3]int{{2, 1, 1}, {2, 1, 1}}, 4), finalSlots())
	want := []Round{
		{Number: 1, Winner: 1, CtSide: 0, FirstDeathSide: intp(1), FirstDeathSteamID: sid(carl), OpeningKillSteamID: sid(alice)},
		{Number: 2, Winner: 0, CtSide: 0, FirstDeathSide: intp(0), FirstDeathSteamID: sid(alice)},
		{Number: 3, Winner: 0, CtSide: 1, FirstDeathSide: intp(1), FirstDeathSteamID: sid(carl)},
		{Number: 4, Winner: 1, CtSide: 1, FirstDeathSide: intp(0), FirstDeathSteamID: sid(bob), OpeningKillSteamID: sid(dave)},
	}
	if !reflect.DeepEqual(got, want) {
		t.Fatalf("got %s", dump(got))
	}
}

func TestRoundsKnowsWhoReconnected(t *testing.T) {
	// Bob leaves during round 1 and comes back in slot 5; at the end slot 1 is empty.
	final := finalSlots()
	delete(final, 1)
	final[5] = Slot{bob, teamT}
	s := scan(
		[]gameEvent{ev(evFreezeEnd), kill(1, 2), {kind: evTeam, slot: 1, team: 0, oldTeam: teamT},
			{kind: evDisconnect, slot: 1, xuid: bob}, kill(0, 3), ev(evRoundOver)},
		[]gameEvent{{kind: evConnect, slot: 5, xuid: bob}, {kind: evTeam, slot: 5, team: teamT},
			ev(evRoundStart), ev(evFreezeEnd), kill(2, 5), kill(3, 5), ev(evRoundOver)},
	)
	got := s.Rounds(twoVsTwo([2][3]int{{1, 1, 0}, {1, 1, 0}}, 2), final)
	want := []Round{
		{Number: 1, Winner: 1, CtSide: 1, FirstDeathSide: intp(0), FirstDeathSteamID: sid(bob), OpeningKillSteamID: sid(carl)},
		{Number: 2, Winner: 0, CtSide: 1, FirstDeathSide: intp(1), FirstDeathSteamID: sid(carl), OpeningKillSteamID: sid(bob)},
	}
	if !reflect.DeepEqual(got, want) {
		t.Fatalf("got %s", dump(got))
	}
}

func TestRoundsGivesNothingWhenTheScoreDoesNotAddUp(t *testing.T) {
	// Side 1 wins the first round, side 0 the second.
	events := []gameEvent{ev(evFreezeEnd), kill(0, 2), kill(1, 2), ev(evRoundOver),
		ev(evRoundStart), ev(evFreezeEnd), kill(2, 0), kill(3, 0), ev(evRoundOver)}
	for name, tc := range map[string]struct {
		summary *Summary
		ok      bool
	}{
		"matching":   {twoVsTwo([2][3]int{{1, 0, 1}, {1, 1, 0}}, 2), true},
		"rounds":     {twoVsTwo([2][3]int{{1, 0, 1}, {1, 1, 0}}, 3), false},
		"score":      {twoVsTwo([2][3]int{{2, 1, 1}, {0, 0, 0}}, 2), false},
		"first half": {twoVsTwo([2][3]int{{1, 1, 0}, {1, 0, 1}}, 2), false},
	} {
		if got := scan(events).Rounds(tc.summary, finalSlots()); (got != nil) != tc.ok {
			t.Errorf("%s: got %s", name, dump(got))
		}
	}
}

func dump(rounds []Round) string {
	out := ""
	for _, r := range rounds {
		fd := "nil"
		if r.FirstDeathSide != nil {
			fd = strconv.Itoa(*r.FirstDeathSide)
		}
		out += "\n" + strconv.Itoa(r.Number) + ": winner " + strconv.Itoa(r.Winner) + " ct " + strconv.Itoa(r.CtSide) +
			" first death side " + fd + " " + r.FirstDeathSteamID + " by " + r.OpeningKillSteamID
	}
	return out
}

// With DEMO set to a CS2 demo, checks the round log against a full parse of the demo, which knows
// each round's winner from the game state.
func TestRoundLogMatchesAFullParse(t *testing.T) {
	path := os.Getenv("DEMO")
	if path == "" {
		t.Skip("set DEMO to a CS2 demo file")
	}

	f, err := os.Open(path)
	if err != nil {
		t.Fatal(err)
	}
	defer f.Close()
	rounds := NewRoundScanner()
	tr := NewTrimmer()
	if _, err := bufio.NewReaderSize(f, 1<<20).WriteTo(multiWriter{tr, rounds}); err != nil {
		t.Fatal(err)
	}
	trimmed, err := tr.Bytes()
	if err != nil {
		t.Fatal(err)
	}
	summary, _, err := ParseTrimmed(trimmed)
	if err != nil {
		t.Fatal(err)
	}
	summary.AddRoundLog(rounds)
	if summary.RoundLog == nil {
		t.Fatal("no round log")
	}

	// The same from a full parse, with sides as the scoreboard orders them (T at the end first).
	type round struct {
		winner, ctSide        int
		firstDeath, openingBy string
	}
	f.Seek(0, 0)
	p := demoinfocs.NewParser(bufio.NewReaderSize(f, 1<<20))
	var want []round
	var current round
	live := false
	sideOfTeam := func(team common.Team) int {
		// Side 0 ends on T; before the switches the teams are the other way round as often as
		// sides have changed. Each player's own team says it directly.
		ct := p.GameState().TeamCounterTerrorists()
		for _, pl := range ct.Members() {
			for i, side := range summary.Sides {
				for _, sp := range side.Players {
					if sp.SteamID == sid(pl.SteamID64) {
						if team == common.TeamCounterTerrorists {
							return i
						}
						return 1 - i
					}
				}
			}
		}
		return -1
	}
	p.RegisterEventHandler(func(events.RoundStart) { current, live = round{}, false })
	p.RegisterEventHandler(func(events.RoundFreezetimeEnd) { current.firstDeath, current.openingBy, live = "", "", true })
	p.RegisterEventHandler(func(e events.Kill) {
		if !live || current.firstDeath != "" || e.Victim == nil {
			return
		}
		current.firstDeath = sid(e.Victim.SteamID64)
		if e.Killer != nil && e.Killer.Team != e.Victim.Team {
			current.openingBy = sid(e.Killer.SteamID64)
		}
	})
	p.RegisterEventHandler(func(e events.RoundEnd) {
		current.winner = sideOfTeam(e.Winner)
		current.ctSide = sideOfTeam(common.TeamCounterTerrorists)
		want = append(want, current)
	})
	if err := p.ParseToEnd(); err != nil {
		t.Fatal(err)
	}

	if len(want) != len(summary.RoundLog) {
		t.Fatalf("full parse has %d rounds, round log %d", len(want), len(summary.RoundLog))
	}
	for i, got := range summary.RoundLog {
		g := round{got.Winner, got.CtSide, got.FirstDeathSteamID, got.OpeningKillSteamID}
		if g != want[i] {
			t.Errorf("round %d: got %+v, full parse %+v", i+1, g, want[i])
		}
	}
	t.Logf("%d rounds checked", len(want))
}

type multiWriter struct {
	a, b interface{ Write([]byte) (int, error) }
}

func (m multiWriter) Write(p []byte) (int, error) {
	if n, err := m.a.Write(p); err != nil {
		return n, err
	}
	return m.b.Write(p)
}

func TestRoundsLeavesOutARoundTheDemoStopsIn(t *testing.T) {
	events := []gameEvent{ev(evFreezeEnd), kill(0, 2), kill(1, 2), ev(evRoundOver),
		ev(evRoundStart), ev(evFreezeEnd), kill(2, 0), kill(3, 0)}
	got := scan(events).Rounds(twoVsTwo([2][3]int{{0, 0, 0}, {1, 1, 0}}, 1), finalSlots())
	if len(got) != 1 || got[0].Winner != 1 {
		t.Fatalf("got %s", dump(got))
	}
}
