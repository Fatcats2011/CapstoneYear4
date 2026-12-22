#!/usr/bin/env bash
# Rebuilds the results show's eight sounds (Assets/Audio/SFX/Results/*.ogg) from Ryan's approved CC0 downloads in
# Logs/results-stage/sounds (git-ignored; read by ffmpeg only, never run). Edits are trims, fades, crossfaded loops, one
# layering and a level cap: nothing is generated. See LICENSES.md "Audio" for each file's source and licence.
# Usage: bash tools/results-stage/build_sounds.sh   (from anywhere; needs ffmpeg on PATH)
set -euo pipefail
cd "$(dirname "$0")/../.."

SRC="Logs/results-stage/sounds"
OUT="Assets/Audio/SFX/Results"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
mkdir -p "$OUT"

PEAK=-3          # every clip's loudest sample ends at or below this many dB (headroom for the mix and for Vorbis overshoot)
QUALITY=5        # libvorbis quality, as good as the project's other .ogg clips need

DRUM="$SRC/MUSCPerc_Drum roll 1 l (ID 2402)_BigSoundBank.com.wav"
TIMPANI="$SRC/369394__terry93d__timpani-c2.wav"
CYMBAL="$SRC/60987__folktelemetry__crash-18-zildjian-a-custom-projection.wav"
CROWD="$SRC/506719__pitchywobble__happy-crowd-at-interval.wav"
APPLAUSE="$SRC/CRWDCheer_Applause concert bar 3 (ID 2481)_BigSoundBank.com.wav"
HOORAY="$SRC/403057__vesperia94__hooray.wav"
SWITCH="$SRC/MECHClik_Industrial switch 2 (ID 3062)_BigSoundBank.com.wav"
TICK="$SRC/450614__breviceps__8-bit-collect-sound-timer-countdown.wav"

# cut IN START LENGTH FILTERS OUT : a piece of a source (float wav), with filters
cut() { ffmpeg -v error -y -ss "$2" -t "$3" -i "$1" -af "$4" -c:a pcm_f32le "$5"; }

# loop PIECE LOOP_LENGTH OVERLAP OUT : a seamless loop. The piece is LOOP_LENGTH + OVERLAP long; its last OVERLAP seconds
# fade out under the first OVERLAP seconds fading in, so the end runs straight on into the start (equal-power fades)
loop() {
  ffmpeg -v error -y -ss "$2" -t "$3" -i "$1" -c:a pcm_f32le "$TMP/tail.wav"
  ffmpeg -v error -y -t "$2" -i "$1" -c:a pcm_f32le "$TMP/head.wav"
  ffmpeg -v error -y -i "$TMP/tail.wav" -i "$TMP/head.wav" -filter_complex "acrossfade=d=$3:c1=qsin:c2=qsin" -c:a pcm_f32le "$4"
}

# finish IN OUT : to Ogg Vorbis, turned down (never up) so its peak is at most PEAK dB
finish() {
  local max gain
  # astats, not volumedetect: volumedetect clips a float file's peaks above 0 dB, hiding how far over they are
  max=$(ffmpeg -hide_banner -i "$1" -af astats=measure_perchannel=none -f null - 2>&1 | sed -n 's/.*Peak level dB: \(-\{0,1\}[0-9.]*\).*/\1/p' | tail -1)
  gain=$(awk -v m="$max" -v p="$PEAK" 'BEGIN { g = p - m; if (g > 0) g = 0; printf "%.2f", g }')
  ffmpeg -v error -y -i "$1" -af "volume=${gain}dB" -c:a libvorbis -q:a "$QUALITY" "$2"
  echo "$(basename "$2"): peak ${max} dB, gain ${gain} dB"
}

# Drum roll: the steady stretch 0.75 s to 3.75 s (before the roll's closing hit), a 2.5 s loop with a 0.5 s crossfaded seam
cut "$DRUM" 0.75 3.0 "anull" "$TMP/drum_piece.wav"
loop "$TMP/drum_piece.wav" 2.5 0.5 "$TMP/drumroll_loop.wav"
finish "$TMP/drumroll_loop.wav" "$OUT/drumroll_loop.ogg"

# Slow beat: one timpani hit, 1 s long with its tail faded out, so it repeats once a second without piling up
cut "$TIMPANI" 0 1.0 "afade=t=in:d=0.003,afade=t=out:st=0.4:d=0.6" "$TMP/drum_slow.wav"
finish "$TMP/drum_slow.wav" "$OUT/drum_slow.ogg"

# Cymbal: the crash from its hit, 4.2 s, the last 1.5 s fading out
cut "$CYMBAL" 0 4.2 "afade=t=in:d=0.003,afade=t=out:st=2.7:d=1.5" "$TMP/cymbal.wav"
finish "$TMP/cymbal.wav" "$OUT/cymbal.ogg"

# Murmur: a steady 12 s stretch (31 s to 44 s of the interval crowd, no shout above the rest), a loop with a 1 s crossfaded seam
cut "$CROWD" 31 13 "anull" "$TMP/murmur_piece.wav"
loop "$TMP/murmur_piece.wav" 12 1 "$TMP/murmur_loop.wav"
finish "$TMP/murmur_loop.wav" "$OUT/murmur_loop.ogg"

# Small cheer: the applause from just before it swells, 2.3 s, the last 0.6 s fading out
cut "$APPLAUSE" 0.15 2.3 "afade=t=in:d=0.05,afade=t=out:st=1.7:d=0.6" "$TMP/cheer.wav"
finish "$TMP/cheer.wav" "$OUT/cheer.ogg"

# Big cheer: the hooray (3.9 s from just before it starts, last 0.9 s fading out) layered with the same applause at 0.8
cut "$HOORAY" 0.2 3.9 "afade=t=in:d=0.005,afade=t=out:st=3.0:d=0.9" "$TMP/hooray.wav"
cut "$APPLAUSE" 0.15 2.3 "afade=t=in:d=0.05,afade=t=out:st=1.7:d=0.6" "$TMP/applause_layer.wav"
ffmpeg -v error -y -i "$TMP/hooray.wav" -i "$TMP/applause_layer.wav" \
  -filter_complex "amix=inputs=2:duration=longest:normalize=0:weights=1 0.8" -c:a pcm_f32le "$TMP/cheer_big.wav"
finish "$TMP/cheer_big.wav" "$OUT/cheer_big.ogg"

# Spotlight clunk: the switch's click and its short ring, 0.5 s, the last 0.25 s fading out
cut "$SWITCH" 0 0.5 "afade=t=in:d=0.002,afade=t=out:st=0.25:d=0.25" "$TMP/spotlight.wav"
finish "$TMP/spotlight.wav" "$OUT/spotlight.ogg"

# Tick: the blip alone, 0.08 s
cut "$TICK" 0 0.08 "afade=t=in:d=0.002,afade=t=out:st=0.06:d=0.02" "$TMP/tick.wav"
finish "$TMP/tick.wav" "$OUT/tick.ogg"
