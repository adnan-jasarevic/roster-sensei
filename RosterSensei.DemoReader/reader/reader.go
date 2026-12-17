// Package reader reads the end-of-match scoreboard of one map from a CS2 demo.
package reader

import (
	"bytes"
	"errors"
	"fmt"
	"io"
	"sort"
	"strconv"
	"strings"

	demoinfocs "github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs"
	common "github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs/common"
	msg "github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs/msg"
	st "github.com/markus-wa/demoinfocs-golang/v5/pkg/demoinfocs/sendtables"
)

type Player struct {
	SteamID       string `json:"steamId"`
	Name          string `json:"name"`
	Kills         int    `json:"kills"`
	Deaths        int    `json:"deaths"`
	Assists       int    `json:"assists"`
	Damage        int    `json:"damage"`
	HeadshotKills int    `json:"headshotKills"`
}

type Coach struct {
	SteamID string `json:"steamId"`
	Name    string `json:"name"`
}

type Side struct {
	Score      int      `json:"score"`
	FirstHalf  int      `json:"firstHalf"`
	SecondHalf int      `json:"secondHalf"`
	Players    []Player `json:"players"`
	Coaches    []Coach  `json:"coaches"`
}

type Summary struct {
	PatchVersion *int   `json:"patchVersion"`
	Fingerprint  string `json:"fingerprint"`
	MapName      string `json:"mapName"`
	Rounds       int    `json:"rounds"`
	Sides        []Side `json:"sides"`
	// Null when the demo's events couldn't be followed through every round. Filled by AddRoundLog.
	RoundLog []Round `json:"roundLog"`

	slots map[int]Slot
}

// AddRoundLog fills RoundLog from a scanner that has seen the whole demo.
func (s *Summary) AddRoundLog(rounds *RoundScanner) {
	s.RoundLog = rounds.Rounds(s, s.slots)
}

func intProp(e st.Entity, name string) int {
	if e == nil {
		return 0
	}
	v, ok := e.PropertyValue(name)
	if !ok || v.Any == nil {
		return 0
	}
	return v.Int()
}

// ErrNeedsWholeDemo means the trimmed demo doesn't hold everything the scoreboard needs. Damage isn't in
// the full snapshots; the game only sends it at the end of each round. When the demo goes on for longer
// than a snapshot interval after the last round, the trimmed part never sees it.
var ErrNeedsWholeDemo = errors.New("the trimmed demo is missing the damage numbers")

// Parse reads the end-of-match scoreboard from a whole demo. Fingerprint is left empty; it's the hash of
// the original file. On failure, patch is still the demo's CS2 patch when its header could be read
// (0 otherwise), so a failure after a game update can be told apart from a broken file.
func Parse(r io.Reader) (summary *Summary, patch int, err error) {
	return parse(r, false)
}

// ParseTrimmed reads the scoreboard from a demo cut down by Trimmer, which gives the same result as Parse
// on the whole demo, or ErrNeedsWholeDemo when it can't.
func ParseTrimmed(demo []byte) (summary *Summary, patch int, err error) {
	return parse(bytes.NewReader(demo), true)
}

func parse(r io.Reader, trimmed bool) (summary *Summary, patch int, err error) {
	p := demoinfocs.NewParser(r)
	defer p.Close()

	var mapName string
	p.RegisterNetMessageHandler(func(m *msg.CDemoFileHeader) {
		mapName = m.GetMapName()
		patch = int(m.GetPatchVersion())
	})

	// The parser panics on data it doesn't understand, e.g. after a CS2 update.
	defer func() {
		if r := recover(); r != nil {
			summary, err = nil, fmt.Errorf("couldn't read the demo: %v", r)
		}
	}()

	if err = p.ParseToEnd(); err != nil && !errors.Is(err, demoinfocs.ErrUnexpectedEndOfDemo) {
		return nil, patch, err
	}

	gs := p.GameState()
	rounds := gs.TotalRoundsPlayed()
	if rounds == 0 {
		return nil, patch, errors.New("the demo has no played rounds")
	}

	// The game keeps each team's score per half on the team entity, and moves it along with the team
	// when sides switch, so the final state is enough. A round restored from a backup is already counted
	// the way it was replayed.
	sides := map[common.Team]*Side{}
	for _, team := range []common.Team{common.TeamTerrorists, common.TeamCounterTerrorists} {
		side := &Side{}
		if ts := gs.Team(team); ts != nil {
			side.Score = ts.Score()
			side.FirstHalf = intProp(ts.Entity, "m_scoreFirstHalf")
			side.SecondHalf = intProp(ts.Entity, "m_scoreSecondHalf")
		}
		sides[team] = side
	}

	// Every player slot at the end, for the round log. A slot is the controller's entity index minus one,
	// the same number game events call userid.
	slots := map[int]Slot{}
	for _, pl := range gs.Participants().All() {
		if pl != nil && pl.Entity != nil && pl.SteamID64 != 0 && !pl.IsBot {
			slots[pl.Entity.ID()-1] = Slot{SteamID: pl.SteamID64, Team: int(pl.Team)}
		}
	}

	for _, pl := range gs.Participants().All() {
		if pl == nil || pl.SteamID64 == 0 || pl.IsBot || pl.Entity == nil {
			continue
		}
		side, ok := sides[pl.Team]
		if !ok {
			continue
		}
		id := strconv.FormatUint(pl.SteamID64, 10)
		if trimmed {
			if v, ok := pl.Entity.PropertyValue("m_pActionTrackingServices.m_iDamage"); !ok || v.Any == nil {
				return nil, patch, ErrNeedsWholeDemo
			}
		}
		kills := intProp(pl.Entity, "m_pActionTrackingServices.m_iKills")
		damage := intProp(pl.Entity, "m_pActionTrackingServices.m_iDamage")
		name := pl.Name
		if v, ok := pl.Entity.PropertyValue("m_iszPlayerName"); ok && v.Any != nil {
			name = v.String()
		}
		// A coach is on a team but never alive (servers also tag them "COACH <name>"). Someone who
		// joined a team and never played is left out too.
		if intProp(pl.Entity, "m_pActionTrackingServices.m_iLiveTime") == 0 && kills == 0 && damage == 0 {
			if trimmed, isCoach := cutCoachTag(name); isCoach {
				side.Coaches = append(side.Coaches, Coach{SteamID: id, Name: trimmed})
			}
			continue
		}
		side.Players = append(side.Players, Player{
			SteamID:       id,
			Name:          name,
			Kills:         kills,
			Deaths:        intProp(pl.Entity, "m_pActionTrackingServices.m_iDeaths"),
			Assists:       intProp(pl.Entity, "m_pActionTrackingServices.m_iAssists"),
			Damage:        damage,
			HeadshotKills: intProp(pl.Entity, "m_pActionTrackingServices.m_iHeadShotKills"),
		})
	}

	out := &Summary{MapName: mapName, Rounds: rounds, slots: slots}
	if patch > 0 {
		v := patch
		out.PatchVersion = &v
	}
	for _, team := range []common.Team{common.TeamTerrorists, common.TeamCounterTerrorists} {
		side := sides[team]
		// Ties broken by Steam ID, so the order is the same on every read.
		sort.Slice(side.Players, func(i, j int) bool {
			if side.Players[i].Kills != side.Players[j].Kills {
				return side.Players[i].Kills > side.Players[j].Kills
			}
			return side.Players[i].SteamID < side.Players[j].SteamID
		})
		sort.Slice(side.Coaches, func(i, j int) bool { return side.Coaches[i].SteamID < side.Coaches[j].SteamID })
		if side.Players == nil {
			side.Players = []Player{}
		}
		if side.Coaches == nil {
			side.Coaches = []Coach{}
		}
		out.Sides = append(out.Sides, *side)
	}
	return out, patch, nil
}

func parseSteamID(s string) (uint64, error) { return strconv.ParseUint(s, 10, 64) }

func formatSteamID(id uint64) string { return strconv.FormatUint(id, 10) }

// "COACH Kairi" becomes "Kairi".
func cutCoachTag(name string) (string, bool) {
	trimmed := strings.TrimSpace(name)
	if len(trimmed) < 5 || !strings.EqualFold(trimmed[:5], "COACH") {
		return trimmed, false
	}
	rest := strings.TrimLeft(trimmed[5:], " :-_|")
	if rest == "" {
		return trimmed, true
	}
	return rest, true
}
