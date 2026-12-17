// Reads a demo the same way the browser does and prints its scoreboard. With -full the whole demo is
// parsed instead of the trimmed one, to compare the two.
package main

import (
	"bufio"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"io"
	"os"
	"runtime"
	"time"

	"demoreader/reader"
)

func main() {
	full := flag.Bool("full", false, "parse the whole demo instead of the trimmed one")
	flag.Parse()
	f, err := os.Open(flag.Arg(0))
	if err != nil {
		panic(err)
	}
	defer f.Close()
	start := time.Now()

	hash := sha256.New()
	rounds := reader.NewRoundScanner()
	in := io.TeeReader(bufio.NewReaderSize(f, 1<<20), io.MultiWriter(hash, rounds))
	var s *reader.Summary
	if *full {
		s, _, err = reader.Parse(in)
		if err == nil {
			_, err = io.Copy(io.Discard, in)
		}
	} else {
		t := reader.NewTrimmer()
		if _, err = io.Copy(t, in); err == nil {
			var demo []byte
			if demo, err = t.Bytes(); err == nil {
				s, _, err = reader.ParseTrimmed(demo)
				if errors.Is(err, reader.ErrNeedsWholeDemo) {
					fmt.Fprintln(os.Stderr, "trimmed demo isn't enough, reading the whole demo")
					if _, err = f.Seek(0, io.SeekStart); err == nil {
						s, _, err = reader.Parse(bufio.NewReaderSize(f, 1<<20))
					}
				}
			}
		}
	}
	if err != nil {
		panic(err)
	}
	s.AddRoundLog(rounds)
	s.Fingerprint = hex.EncodeToString(hash.Sum(nil))
	b, _ := json.MarshalIndent(s, "", " ")
	fmt.Println(string(b))
	var m runtime.MemStats
	runtime.ReadMemStats(&m)
	fmt.Fprintf(os.Stderr, "%.1fs sys=%dMB\n", time.Since(start).Seconds(), m.Sys/1048576)
}
