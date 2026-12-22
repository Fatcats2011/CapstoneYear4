#!/usr/bin/env bash
# Two listening mixes of the results show's sound, built from the finished clips (Assets/Audio/SFX/Results) at the
# volumes ResultsSound has and at the beats RevealRules times, for a person to hear what Unity would play:
#   Logs/results-stage/show/reveal-sound-ordinary.wav   four players, a clear winner
#   Logs/results-stage/show/reveal-sound-close.wav      a close finish: the slow beat and the count-up's ticks
# The results music comes in at the Winner beat at its in-game volume. A listening aid only (nothing here ships); the
# constants are read from the C# so the mixes follow the game. Needs ffmpeg on PATH; run build_sounds.sh first.
set -euo pipefail
cd "$(dirname "$0")/../.."

CLIPS="Assets/Audio/SFX/Results"
MUSIC="Assets/Audio/Music/Results_Feb26.wav"
MUSIC_VOLUME=0.1   # Assets/Audio/Audio Objects/Music/Results Theme.asset
OUT="Logs/results-stage/show"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
mkdir -p "$OUT"

const() { sed -n "s/.*const float $2 = \([0-9.]*\)f\{0,1\};.*/\1/p" "$1" | head -1; }
# a "A = x, B = y, ..." line of constants: the one named
multi() { sed -n "s/.*[ ,]$2 = \([0-9.]*\)f\{0,1\}[,;].*/\1/p" "$1" | head -1; }
SOUND=Assets/Scripts/Menu/ResultsSound.cs
RULES=Assets/Scripts/Menu/RevealRules.cs
REVEAL=Assets/Scripts/Menu/ResultsReveal.cs
V_ROLL=$(const $SOUND DRUM_ROLL_VOLUME);  V_SLOW=$(const $SOUND DRUM_SLOW_VOLUME)
V_CYMBAL=$(const $SOUND CYMBAL_VOLUME);   V_MURMUR=$(const $SOUND MURMUR_VOLUME)
V_CHEER=$(const $SOUND CHEER_VOLUME);     V_BIG=$(const $SOUND BIG_CHEER_VOLUME)
V_SPOT=$(const $SOUND SPOTLIGHT_VOLUME);  V_TICK=$(const $SOUND TICK_VOLUME)
FADE=$(const $SOUND DRUM_FADE); TICKS=$(const $SOUND MAX_TICKS_PER_SECOND)
DUCK=$(const $SOUND DUCK_SHARE); DUCK_C=$(const $SOUND CHEER_DUCK); DUCK_B=$(const $SOUND BIG_CHEER_DUCK); DUCK_F=$(const $SOUND DUCK_FADE)
OPEN=$(multi $RULES OPEN); SETTLE=$(multi $RULES SETTLE); REVEAL_LEN=$(multi $RULES REVEAL)
STAND=$(multi $RULES STAND_OFF); EXTRA=$(multi $RULES CLOSE_EXTRA); WIN=$(multi $RULES WINNER)
ROAM=$(const $REVEAL ROAM); SINK=$(multi $REVEAL SINK); RISE=$(multi $REVEAL RISE); STALL=$(const $REVEAL COUNT_STALL)
TAIL=6   # seconds of the show after the winner's beat

# The count-up's tick train: one tick, padded to the rate's period, repeated
ffmpeg -v error -y -i "$CLIPS/tick.ogg" -af "aresample=48000,apad=whole_dur=$(awk -v r="$TICKS" 'BEGIN{printf "%.6f",1/r}')" -c:a pcm_f32le "$TMP/tick_period.wav"

# mix NAME CLOSE : 4 players, 4th and 3rd revealed one after another, then the stand-off and the winner
mix() {
  local name=$1 close=$2
  local standoff_len winner_at total
  standoff_len=$(awk -v s="$STAND" -v e="$EXTRA" -v c="$close" 'BEGIN{print s + (c ? e : 0)}')
  local reveal4=$(awk -v a="$OPEN" -v b="$SETTLE" 'BEGIN{print a+b}')
  local reveal3=$(awk -v a="$reveal4" -v r="$REVEAL_LEN" 'BEGIN{print a+r}')
  local standoff_at=$(awk -v a="$reveal3" -v r="$REVEAL_LEN" 'BEGIN{print a+r}')
  winner_at=$(awk -v a="$standoff_at" -v l="$standoff_len" 'BEGIN{print a+l}')
  total=$(awk -v w="$winner_at" -v t="$TAIL" 'BEGIN{print w+t}')

  # (clip, start second, seconds to keep (0: all), volume) of each sound; loops via -stream_loop
  local inputs=() chains=() labels=() n=0
  add() { # file start length volume loop
    local file=$1 start=$2 len=$3 vol=$4 loop=${5:-0} filt="aresample=48000,aformat=channel_layouts=stereo"
    [ "$len" != 0 ] && filt="$filt,atrim=end=$len,afade=t=out:st=$(awk -v l="$len" -v f="$FADE" 'BEGIN{print l-f}'):d=$FADE"
    [ "$loop" = 1 ] && inputs+=(-stream_loop -1)
    inputs+=(-i "$file")
    chains+=("[$n:a]$filt,volume=$vol,adelay=$(awk -v s="$start" 'BEGIN{printf "%d",s*1000}')|$(awk -v s="$start" 'BEGIN{printf "%d",s*1000}')[a$n]")
    labels+=("[a$n]"); n=$((n+1))
  }

  # The drum: the roll to the stand-off (a close one: then the slow beat), each ending in a short fade
  local ducks=()
  if [ "$close" = 1 ]; then
    add "$CLIPS/drumroll_loop.ogg" 0 "$(awk -v a="$standoff_at" -v f="$FADE" 'BEGIN{print a+f}')" "$V_ROLL" 1
    add "$CLIPS/drum_slow.ogg" "$(awk -v a="$standoff_at" -v f="$FADE" 'BEGIN{print a+f}')" "$(awk -v w="$winner_at" -v a="$standoff_at" -v f="$FADE" 'BEGIN{print w-a-f+f}')" "$V_SLOW" 1
  else
    add "$CLIPS/drumroll_loop.ogg" 0 "$(awk -v w="$winner_at" -v f="$FADE" 'BEGIN{print w+f}')" "$V_ROLL" 1
  fi
  # An arrival: the spotlight stops after the roam, the ghost lands (and the crowd cheers) a sink and a rise later
  for beat in "$reveal4" "$reveal3"; do
    local stop land
    stop=$(awk -v b="$beat" -v r="$ROAM" 'BEGIN{print b+r}')
    land=$(awk -v s="$stop" -v a="$SINK" -v b="$RISE" 'BEGIN{print s+a+b}')
    add "$CLIPS/spotlight.ogg" "$stop" 0 "$V_SPOT"
    add "$CLIPS/cheer.ogg" "$land" 0 "$V_CHEER"
    ducks+=("$land $DUCK_C")
  done
  # The count-up's ticks, as many as the limit allows, while the scores climb (they stall at COUNT_STALL of the beat)
  if [ "$close" = 1 ]; then
    add "$TMP/tick_period.wav" "$standoff_at" "$(awk -v l="$standoff_len" -v s="$STALL" 'BEGIN{print l*s}')" "$V_TICK" 1
  fi
  # The winner: cymbal and big cheer together, the music after them
  add "$CLIPS/cymbal.ogg" "$winner_at" 0 "$V_CYMBAL"
  add "$CLIPS/cheer_big.ogg" "$winner_at" 0 "$V_BIG"
  ducks+=("$winner_at $DUCK_B")
  add "$MUSIC" "$winner_at" 0 "$MUSIC_VOLUME"

  # The murmur under the whole show, dipping under each cheer
  local dip="0" d
  for d in "${ducks[@]}"; do
    local a=${d% *} hold=${d#* }
    dip="max($dip,clip(min((t-$a)/$DUCK_F,($a+$hold+$DUCK_F-t)/$DUCK_F),0,1))"
  done
  inputs+=(-stream_loop -1 -i "$CLIPS/murmur_loop.ogg")
  chains+=("[$n:a]aresample=48000,aformat=channel_layouts=stereo,volume=$V_MURMUR,volume='1-(1-$DUCK)*$dip':eval=frame[a$n]")
  labels+=("[a$n]"); n=$((n+1))

  local graph; graph=$(IFS=';'; echo "${chains[*]}")
  ffmpeg -v error -y "${inputs[@]}" -filter_complex "$graph;$(printf '%s' "${labels[@]}")amix=inputs=$n:duration=longest:normalize=0,atrim=end=$total" \
    -c:a pcm_f32le "$TMP/$name.wav"
  local peak; peak=$(ffmpeg -hide_banner -i "$TMP/$name.wav" -af astats=measure_perchannel=none -f null - 2>&1 | sed -n 's/.*Peak level dB: \(-\{0,1\}[0-9.]*\).*/\1/p' | tail -1)
  ffmpeg -v error -y -i "$TMP/$name.wav" -c:a pcm_s16le "$OUT/$name.wav"
  echo "$name.wav: ${total}s, winner beat at ${winner_at}s, peak ${peak} dB"
}

mix reveal-sound-ordinary 0
mix reveal-sound-close 1
