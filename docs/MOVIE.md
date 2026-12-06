# The disc's movies

The disc carries its films as `.PSS` files under `BGM/`. This is what each file holds, how this repository reads it,
and what is left unproven. Everything below was measured on the player's own disc.

| File | Bytes |
| --- | --- |
| `OPEN01.PSS` | 71,041,028 |
| `OPEN02/03/05/07/10.PSS` | 71,335,940 |
| `OPEN09.PSS` | 71,221,252 |
| `OPEN12.PSS` | 71,041,028 |
| `STOP01.PSS` | 37,765,124 |
| `STOP02.PSS` | 37,814,276 |
| `STOP03/04.PSS` | 37,765,124 |
| `END001.PSS` | 161,677,316 |
| `DUMMY.PSS` | 1,622,020 |

The films are played as they are: the installation copies the disc's files byte for byte and nothing is converted, so
what plays is the disc's own picture and the disc's own sound. The player is this repository's own code — no
third-party decoder is used or shipped.

## The container

A `.PSS` file is an MPEG-2 **program stream**: packs, a program stream map, and packets of elementary streams.

- The **picture** is in stream `0xE0`. Its packets carry two flag bytes, one length byte and a few header bytes, and
  then the elementary stream itself; the first start code sits at offset 16 of the first picture packet.
- The **sound** is in private stream 1 (`0x1BD`). Its packets have the same shape, and then carry the console's
  sub-stream header `FF A0 00 00`, the `SShd` block (size 24: codec 1, rate 48000, channels 2, interleave 512, and
  eight bytes of loop points), the `SSbd` block, its size, and then the sound's own data.

Every one of the disc's movies carries the sub-stream header `FF A0 00 00`; the `FF A1` form is the one the console's
own movies use, and the reader takes `0xA1` when a file carries it and `0xA0` otherwise.

## The picture

The picture is MPEG-2 video, as ISO/IEC 13818-2 defines it:

| | |
| --- | --- |
| Size | 640 by 448 |
| Rate | 30 pictures a second (the frame rate code 5) |
| Colour | 4:2:0, the chroma of a pair of lines standing for the pair |
| Bit rate | 4 Mbit/s |
| Pictures in `OPEN01.PSS` | 3060 |
| Sequences (GOPs) | 218 |
| Slices a picture | 28, one for each row of macroblocks |

The stream's own header says the picture is 4:2:0; the field's value of zero means the same thing, and the reader
takes it as such.

The pictures are **not** in the order they are coded. The stream codes an I picture, then a P picture, then the B
pictures that belong between them, and the temporal references put the display order back together: the pictures
arrive as I, P, B, P, B, B and so on, 218 I pictures, 860 P pictures and 1982 B pictures over the whole film.

A picture's header is four bytes, the picture coding extension is four bits followed by eight bytes of payload, and
the slices are padded to a multiple of eight bytes. The forward and backward codes are I `15 15 15 15`, P `1 1 15 15`
and B `1 1 1 1`.

The film is **interlaced**: the picture coding extension marks the sequence as interlaced, and 26,516 macroblocks
across 1,529 of the 3,060 pictures predict from a field rather than from a whole frame. That is the part of the
decoder with the most to get right, and the field's own motion, its two lines, and the pictures that are skipped
without a difference of their own, are all part of why the film comes out right.

## The sound

The sound is plain 16-bit PCM — codec 1 — at 48,000 Hz in two channels. The console's own format writes it in
blocks of `interleave` bytes that alternate between the channels: a 512-byte block holds one channel's 256 samples,
the next block the other channel's, and so on. The reader turns that into interleaved stereo, little-endian, which is
what the mixer wants.

For `OPEN01.PSS` that is 19,586,048 bytes — 4,896,512 frames, 102.01 seconds. The film is 3060 pictures at 30 a
second, which is 102 seconds: the sound and the picture are the same length to the frame.

## Who owns what

| | |
| --- | --- |
| `addons/wol_engine/core/Media/Mpeg2VideoDecoder.cs` | the picture: the bit reader, the tables of the standard, the macroblocks and the motion compensation |
| `addons/wol_engine/core/Media/Mpeg2VideoFrame.cs` | the picture's colours: the three planes, and the television-range red, green and blue |
| `addons/wol_engine/core/Media/IMovie.cs` | what a movie is: its pictures, its rate and its sound |
| `addons/wol_engine/core/PS2/PS2ProgramStream.cs` | the console's container: the packs, the packets, the picture's stream and the console's sound tracks |
| `addons/wol_engine/core/PS2/PS2Movie.cs` | the console's movie: the picture it carries and the sound it carries |
| `addons/wol_engine/core/PS2/PS2MovieAudio.cs` | the sound track: the sub-stream header, `SShd`, `SSbd`, PS ADPCM and plain sound |
| `addons/wol_engine/runtime/media/MoviePlayer.cs` | the presentation: the picture on the screen and the sound through the mixer |
| `scenes/title/TitleSequence.cs` | the wiring: the title opens the console's movie and hands it to the engine's player |

The engine holds the formats, because they are the console's formats and not this game's own, and the player, because
every game for this console plays its films the same way. The game holds only the wiring: which film the title opens
and what it says when the film is not there.

## The player

The engine's `MoviePlayer` opens the movie's sound whole so that the picture and the sound begin together, and then
shows the pictures as the sound reaches them: **the sound is the clock**. The picture on the screen is the one the sound
has got to, so the two keep step however long the decoder takes. Where the sound does not move — a machine with no
sound, or a driver that does not play — the wall's own time stands in for it.

The picture is 640 by 448 and is shown on a 4:3 screen, in the same frame the title screen uses, so the console's
picture and the game's own picture sit in the same place.

## How it was checked

The decoder was written against the standard and then compared with another decoder's output over the whole film:
across all 3,060 pictures the mean difference of the light is 0.12 of a level out of 255. 3,046 of the pictures differ
by less than one level and every one of them by less than two; the worst differs by 1.6. The pictures that are I
pictures are almost exact (a mean of 0.05, a maximum of 0.07), which says the residual decoding is right.

On synthetic streams — flat, a checker board, a gradient, and a pattern that moves, in progressive and in interlaced
pictures, with the alternate scan and with the second table of the standard — the decoder is exact, or within one
level where the inverse transform rounds.

**Fourteen pictures differ by more than one level.** They are the pictures after a fast pan in one scene of the film,
and the difference is in the residual of the macroblocks that carry one. The prediction is right there — the
macroblocks that carry no residual are exact — so the difference is in the coefficients of those macroblocks, and
the stream is the only one available that shows it: the film uses the non-linear quantiser, which no encoder that
could be used to make a test stream produces.

The sound was checked the same way and is **byte for byte** what an independent extraction of the same file gives.

The contract test `tests/MovieContracts.cs` reads the whole picture of the opening movie through the engine
(3,060 pictures of 640 by 448 at 30 a second), reads the sound (48,000 Hz, two channels, about 102 seconds, a whole
number of samples), and then plays the movie over the title screen and looks at the picture that reaches the screen.

## Checks

```sh
godot-dotnet --headless --path . res://tests/movie_contracts.tscn -- --install-root=.work/install-test
# the film played to its end, which takes as long as the film does:
godot-dotnet --headless --path . res://tests/movie_contracts.tscn -- --install-root=.work/install-test --wait-for-the-end
gamescope --backend headless -w 1280 -h 720 -W 1280 -H 720 -- \
    godot-dotnet --fixed-fps 60 --display-driver x11 --audio-driver Dummy --path . res://tests/movie_contracts.tscn \
    -- --install-root=.work/install-test --capture=.work/captures
```

The capture saves the screen (`movie.png`) and the picture the player holds (`movie_picture.png`).

## What is not established

- **The retail's own presentation of the films.** The disc's films are played by the console's own player, which this
  repository has not seen. What the films look like on the console — whether they are letterboxed, whether the
  picture is stretched, whether a film can be skipped and what the word for it is (`Exit movie`, in the disc's own
  table of words) — is not established. The title screen's `Opening movie` item plays the film and waits for it; it
  cannot be skipped.
- **The fourteen pictures that differ from the reference decoder.** See above.
- **The films other than `OPEN01.PSS`.** They are read by the same reader, but only the opening film has been played
  through.
