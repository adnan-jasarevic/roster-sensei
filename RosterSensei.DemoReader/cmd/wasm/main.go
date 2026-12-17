//go:build js && wasm

// Runs in a Web Worker next to worker.js, which unpacks the demo, hashes it and streams it in here.
// Exposes:
//
//	newDemoReader(whole) -> { write(bytes): Promise, finish(): Promise<string> }
//	zipDemoEntry(file) -> Promise<{ offset, method, size }>
//	bzip2Reader(file, onProgress) -> { read(): Promise<Uint8Array | null> }
package main

import (
	"archive/zip"
	"bufio"
	"compress/bzip2"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"runtime/debug"
	"strings"
	"syscall/js"

	"demoreader/reader"
)

func await(promise js.Value) (js.Value, error) {
	done := make(chan struct{})
	var value js.Value
	var failure error
	onOk := js.FuncOf(func(_ js.Value, args []js.Value) any {
		value = args[0]
		close(done)
		return nil
	})
	onErr := js.FuncOf(func(_ js.Value, args []js.Value) any {
		failure = errors.New(args[0].Call("toString").String())
		close(done)
		return nil
	})
	defer onOk.Release()
	defer onErr.Release()
	promise.Call("then", onOk, onErr)
	<-done
	return value, failure
}

// Runs work in its own goroutine, so it may wait on other goroutines, and settles a Promise with it.
func promise(work func() (any, error)) js.Value {
	return js.Global().Get("Promise").New(js.FuncOf(func(_ js.Value, settle []js.Value) any {
		resolve, reject := settle[0], settle[1]
		go func() {
			var value any
			var err error
			func() {
				// The demo parser panics on data it doesn't understand, e.g. after a CS2 update.
				defer func() {
					if r := recover(); r != nil {
						err = fmt.Errorf("couldn't read the demo: %v", r)
					}
				}()
				value, err = work()
			}()
			if err != nil {
				reject.Invoke(jsError(err))
				return
			}
			resolve.Invoke(value)
		}()
		return nil
	}))
}

// The demo's CS2 patch rides along on the error when its header was read, so the page can report a
// likely game update. needsWhole asks the worker to stream the demo again into a whole-demo reader.
type readError struct {
	err   error
	patch int
}

func (e readError) Error() string { return e.err.Error() }
func (e readError) Unwrap() error { return e.err }

func jsError(err error) js.Value {
	failure := js.Global().Get("Error").New(err.Error())
	var re readError
	if errors.As(err, &re) {
		failure.Set("patchVersion", re.patch)
	}
	failure.Set("needsWhole", errors.Is(err, reader.ErrNeedsWholeDemo) || errors.Is(err, reader.ErrNoFullPackets))
	return failure
}

func bytesFromJS(v js.Value) []byte {
	b := make([]byte, v.Get("length").Int())
	js.CopyBytesToGo(b, v)
	return b
}

func summaryJSON(summary *reader.Summary, fingerprint string) (any, error) {
	summary.Fingerprint = fingerprint
	out, err := json.Marshal(summary)
	return string(out), err
}

// Keeps the start of the demo and the part since its last full snapshot, then reads the scoreboard
// from those. Most of a demo is only looked at for its frame headers.
func trimmedReader() map[string]any {
	trimmer := reader.NewTrimmer()
	rounds := reader.NewRoundScanner()
	return map[string]any{
		"write": js.FuncOf(func(_ js.Value, args []js.Value) any {
			chunk := bytesFromJS(args[0])
			return promise(func() (any, error) {
				if _, err := trimmer.Write(chunk); err != nil {
					return nil, err
				}
				_, err := rounds.Write(chunk)
				return nil, err
			})
		}),
		"finish": js.FuncOf(func(_ js.Value, args []js.Value) any {
			fingerprint := args[0].String()
			return promise(func() (any, error) {
				demo, err := trimmer.Bytes()
				if err != nil {
					return nil, err
				}
				trimmer = nil
				summary, patch, err := reader.ParseTrimmed(demo)
				if err != nil {
					return nil, readError{err, patch}
				}
				summary.AddRoundLog(rounds)
				rounds = nil
				return summaryJSON(summary, fingerprint)
			})
		}),
	}
}

// The parser stops reading at the demo's end marker or at an error. Bytes after that aren't needed, and
// finish reports which one it was.
var errParseDone = errors.New("the demo reader stopped")

type parseResult struct {
	summary *reader.Summary
	patch   int
	err     error
}

// Parses the whole demo as it streams in. Slower, but works for every demo.
func wholeReader() map[string]any {
	pr, pw := io.Pipe()
	rounds := reader.NewRoundScanner()
	done := make(chan parseResult, 1)
	go func() {
		var res parseResult
		defer func() {
			if r := recover(); r != nil {
				res = parseResult{nil, res.patch, fmt.Errorf("couldn't read the demo: %v", r)}
			}
			// Unblocks a write that is still waiting when parsing stops early.
			pr.CloseWithError(errParseDone)
			done <- res
		}()
		res.summary, res.patch, res.err = reader.Parse(bufio.NewReaderSize(pr, 1<<20))
	}()

	return map[string]any{
		"write": js.FuncOf(func(_ js.Value, args []js.Value) any {
			chunk := bytesFromJS(args[0])
			return promise(func() (any, error) {
				rounds.Write(chunk)
				if _, err := pw.Write(chunk); err != nil && !errors.Is(err, errParseDone) {
					return nil, err
				}
				return nil, nil
			})
		}),
		"finish": js.FuncOf(func(_ js.Value, args []js.Value) any {
			fingerprint := args[0].String()
			return promise(func() (any, error) {
				pw.Close()
				res := <-done
				if res.err != nil {
					return nil, readError{res.err, res.patch}
				}
				res.summary.AddRoundLog(rounds)
				return summaryJSON(res.summary, fingerprint)
			})
		}),
	}
}

func newDemoReader(_ js.Value, args []js.Value) any {
	if len(args) > 0 && args[0].Truthy() {
		return js.ValueOf(wholeReader())
	}
	return js.ValueOf(trimmedReader())
}

// Reads a JS Blob through blob.slice(...).arrayBuffer().
type blobReader struct {
	blob       js.Value
	size       int64
	offset     int64
	onProgress js.Value
}

func newBlobReader(file, onProgress js.Value) *blobReader {
	return &blobReader{blob: file, size: int64(file.Get("size").Float()), onProgress: onProgress}
}

func (b *blobReader) ReadAt(p []byte, off int64) (int, error) {
	if off >= b.size {
		return 0, io.EOF
	}
	end := min(off+int64(len(p)), b.size)
	buffer, err := await(b.blob.Call("slice", off, end).Call("arrayBuffer"))
	if err != nil {
		return 0, err
	}
	n := js.CopyBytesToGo(p, js.Global().Get("Uint8Array").New(buffer))
	if int64(n) < int64(len(p)) {
		return n, io.EOF
	}
	return n, nil
}

func (b *blobReader) Read(p []byte) (int, error) {
	n, err := b.ReadAt(p, b.offset)
	b.offset += int64(n)
	if b.onProgress.Type() == js.TypeFunction && b.size > 0 {
		b.onProgress.Invoke(float64(b.offset) / float64(b.size))
	}
	if err == io.EOF && n > 0 {
		err = nil
	}
	return n, err
}

// Finds the one demo in a zip, so the worker can unpack it with the browser's own inflater. Only the
// zip's directory at the end of the file is read here.
func zipDemoEntry(_ js.Value, args []js.Value) any {
	file := newBlobReader(args[0], js.Undefined())
	return promise(func() (any, error) {
		archive, err := zip.NewReader(file, file.size)
		if err != nil {
			return nil, err
		}
		var entry *zip.File
		for _, f := range archive.File {
			if strings.HasSuffix(strings.ToLower(f.Name), ".dem") {
				if entry != nil {
					return nil, errors.New("the zip holds more than one demo; zip one map at a time")
				}
				entry = f
			}
		}
		if entry == nil {
			return nil, errors.New("the zip holds no .dem file")
		}
		if entry.Flags&0x1 != 0 {
			return nil, errors.New("the zip is password protected")
		}
		if entry.Method != zip.Store && entry.Method != zip.Deflate {
			return nil, errors.New("the zip is packed in a way the reader doesn't know; zip it again with the usual settings")
		}
		offset, err := entry.DataOffset()
		if err != nil {
			return nil, err
		}
		return map[string]any{
			"offset": float64(offset),
			"method": int(entry.Method),
			"size":   float64(entry.CompressedSize64),
		}, nil
	})
}

// Unpacks a .bz2 demo piece by piece. Browsers have no bzip2 of their own.
func bzip2Reader(_ js.Value, args []js.Value) any {
	unpacked := bzip2.NewReader(bufio.NewReaderSize(newBlobReader(args[0], args[1]), 1<<20))
	buf := make([]byte, 1<<20)
	return js.ValueOf(map[string]any{
		"read": js.FuncOf(func(_ js.Value, _ []js.Value) any {
			return promise(func() (any, error) {
				n, err := io.ReadFull(unpacked, buf)
				if n == 0 && (err == io.EOF || err == io.ErrUnexpectedEOF) {
					return nil, nil
				}
				if err != nil && err != io.ErrUnexpectedEOF {
					return nil, err
				}
				chunk := js.Global().Get("Uint8Array").New(n)
				js.CopyBytesToJS(chunk, buf[:n])
				return chunk, nil
			})
		}),
	})
}

func main() {
	// Fewer garbage collections: the browser has the memory, and single-threaded GC is the main cost.
	debug.SetGCPercent(400)
	js.Global().Set("newDemoReader", js.FuncOf(newDemoReader))
	js.Global().Set("zipDemoEntry", js.FuncOf(zipDemoEntry))
	js.Global().Set("bzip2Reader", js.FuncOf(bzip2Reader))
	select {}
}
