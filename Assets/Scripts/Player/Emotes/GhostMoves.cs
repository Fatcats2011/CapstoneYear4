using System;
using System.Collections.Generic;
using UnityEngine;
using static PodiumActs;

/// <summary>
/// The catalogue of ghost emote versions: the body's part in code, and for some a hand clip (GhostEmotes.fbx) whose
/// length is the move's.
/// Every move starts and ends at rest, except entrances, which start hidden. A move that reads only with a hat on is
/// flagged NeedsHat (WithHat): GhostEmotes doesn't pick it for a hatless ghost (the hat is the main read: lifted, spun,
/// thrown, clamped or left behind). A hat bump on the side (1a, 3b, 5c, 13a, 24a) or a hand at the head (23a) isn't
/// flagged: with no hat those still read as the body's move
/// </summary>
public static class GhostMoves
{
    static readonly GhostMove[] none = new GhostMove[0];
    static readonly GhostMove[] all = Build();
    static readonly Dictionary<GhostAction, GhostMove[]> byAction = Group(all);

    /// <summary>The versions of an action (empty when it has none yet)</summary>
    public static GhostMove[] For(GhostAction action)
    {
        GhostMove[] moves;
        return byAction.TryGetValue(action, out moves) ? moves : none;
    }

    /// <summary>Every version of every action</summary>
    public static IEnumerable<GhostMove> All
    {
        get { return all; }
    }

    static Dictionary<GhostAction, GhostMove[]> Group(GhostMove[] moves)
    {
        Dictionary<GhostAction, List<GhostMove>> lists = new Dictionary<GhostAction, List<GhostMove>>();
        foreach (GhostMove move in moves)
        {
            if (!lists.ContainsKey(move.Action))
                lists[move.Action] = new List<GhostMove>();
            lists[move.Action].Add(move);
        }

        Dictionary<GhostAction, GhostMove[]> result = new Dictionary<GhostAction, GhostMove[]>();
        foreach (KeyValuePair<GhostAction, List<GhostMove>> pair in lists)
            result[pair.Key] = pair.Value.ToArray();
        return result;
    }

    // 0 to 1 over the span from..to, clamped
    static float Span(float t, float from, float to)
    {
        return Mathf.Clamp01((t - from) / (to - from));
    }

    // Whole turns: eased from 0 to that many degrees, and back to exactly 0 at the end (the same look as the full turn)
    static float Turn(float degrees, float t)
    {
        return t >= 1f ? 0f : degrees * Smooth(t);
    }

    // Eased 0 to 1 over the span from..to (0 before, 1 after)
    static float In(float t, float from, float to)
    {
        return Smooth(Span(t, from, to));
    }

    // One hump over the span from..to: 0 outside it
    static float Bump(float t, float from, float to)
    {
        return t <= from || t >= to ? 0f : Arc(Span(t, from, to));
    }

    // Up over the first share of from..to, held, down over the last: 0 outside it
    static float Window(float t, float from, float to, float rise, float fall)
    {
        return Hold(Span(t, from, to), rise, fall);
    }

    // That many smooth hops, each a little lower than the last: 0 at both ends and between hops, never below 0. Unlike
    // PodiumActs.Bounces (abs of a sine) it eases into and out of each landing, so a run of hops bobs instead of jerking
    static float Hops(float t, int count)
    {
        t = Mathf.Clamp01(t);
        float s = Mathf.Sin(Mathf.PI * count * t);
        return s * s * (1f - 0.35f * t);
    }

    // A knock that dies away: a sine of that many cycles a second (over a move of that length, s), fading as it goes and
    // gone by the end. 0 at both ends
    static float Ring(float t, float length, float hertz, float damping)
    {
        return Mathf.Sin(2f * Mathf.PI * hertz * length * t) * Mathf.Exp(-damping * t) * (1f - In(t, .7f, 1f));
    }

    // Side to side: +1 at "at" and every period after, -1 half a period after each
    static float Swing(float t, float at, float period)
    {
        return Mathf.Cos(2f * Mathf.PI * (t - at) / period);
    }

    // The part 1 turn round to the camera: turned by "turned", back from "back", the head leading: it starts each
    // turn first (round and back) and the body follows a beat later, both there by "turned" and home by the end.
    // The body turns far enough (140) to face the camera three-quarters on, so the hand clips' left and right still
    // read as its sides (at 100 it is side-on and one hand ends up across the face); the head adds 35 to face it
    static GhostPose Round(float t, float s, float turned, float back)
    {
        float lag = 0.35f;
        float head = In(t, 0f, turned * (1f - lag)) * (1f - In(t, back, 1f - (1f - back) * lag));
        float body = In(t, turned * lag, turned) * (1f - In(t, back + (1f - back) * lag, 1f));
        return P(yaw: s * 140f * body, headYaw: s * 35f * head);
    }

    // A version with a hand clip: its state is GE_<spec id>_<name without spaces>, and its length is the clip's
    static GhostMove Clip(GhostAction action, string id, string name, float length, Func<float, float, GhostPose> at,
        bool entrance = false)
    {
        return new GhostMove(action, name, length, at, entrance, GhostExtra.None, "GE_" + id + "_" + name.Replace(" ", ""));
    }

    static GhostPose P(float lift = 0f, float push = 0f, float shift = 0f, float pitch = 0f, float yaw = 0f,
        float roll = 0f, float tall = 1f, float wide = 1f, float headYaw = 0f, float headPitch = 0f,
        float headRoll = 0f, float headPop = 0f, float tailUp = 0f, float tailWag = 0f, float hatLift = 0f,
        float hatSpin = 0f, float hatTip = 0f, float fade = 0f, float hatFade = 0f, float hatShift = 0f)
    {
        return new GhostPose
        {
            Lift = lift, Push = push, Shift = shift, Pitch = pitch, Yaw = yaw, Roll = roll, Tall = tall, Wide = wide,
            HeadYaw = headYaw, HeadPitch = headPitch, HeadRoll = headRoll, HeadPop = headPop,
            TailUp = tailUp, TailWag = tailWag, HatLift = hatLift, HatShift = hatShift, HatSpin = hatSpin, HatTip = hatTip,
            Fade = fade, HatFade = hatFade
        };
    }

    static GhostMove[] Build()
    {
        return new[]
        {
            /// <summary>1a: shoulders bounce, head tips back and the body shakes side to side, the hat jiggling up with each laugh</summary>
            new GhostMove(GhostAction.Cackle, "Shoulder Shake", 2.0f, (t, s) =>
                P(lift: 0.3f * Hops(t, 4), headPitch: -35f * Hold(t, .15f, .2f), roll: 16f * Wave(t, 4),
                    headRoll: -8f * Wave(Span(t, .05f, 1f), 4), hatLift: 0.25f * Hops(Span(t, .03f, 1f), 4))),

            /// <summary>1c: turns round to the camera and cackles, head thrown back, hopping and shaking with laughter</summary>
            new GhostMove(GhostAction.Cackle, "Turn And Cackle", 2.2f, (t, s) =>
            {
                float h = Hold(t, .2f, .2f);
                float hop = Mathf.Sin(4f * Mathf.PI * Span(t, .1f, .9f));
                return P(yaw: s * 100f * h, headYaw: s * 60f * h, lift: 0.2f * h * hop * hop,
                    headPitch: -25f * h, roll: s * 8f * h * Wave(t, 5));
            }),

            /// <summary>2a: pumps a fist overhead three times, bouncing with each pump (hand clip)</summary>
            new GhostMove(GhostAction.FistShake, "Fist Pump", 1.7f, (t, s) =>
                P(lift: 0.12f * Hops(t, 3)), false, GhostExtra.None, "GE_2a_FistPump"),

            /// <summary>5b: the hat floats up and spins once, then settles</summary>
            new GhostMove(GhostAction.Wheee, "Floating Hat", 1.5f, (t, s) =>
                P(hatLift: 1.5f * Hold(t, .25f, .2f), hatSpin: Turn(360f, t))).WithHat(),

            /// <summary>6a: head rolls round in a circle, dizzy</summary>
            new GhostMove(GhostAction.SeeingStars, "Head Rolls", 2.0f, (t, s) =>
            {
                float e = Hold(t, .1f, .3f);
                return P(headRoll: 35f * Mathf.Sin(4f * Mathf.PI * t) * e,
                    headPitch: 25f * (1f - Mathf.Cos(4f * Mathf.PI * t)) * 0.5f * e,
                    roll: 10f * Mathf.Sin(4f * Mathf.PI * t) * e);
            }),

            /// <summary>6b: sways side to side like it might fall over</summary>
            new GhostMove(GhostAction.SeeingStars, "Sway", 2.0f, (t, s) =>
                P(roll: 28f * Wave(t, 2))),

            /// <summary>6c: the hat spins round twice above the head</summary>
            new GhostMove(GhostAction.SeeingStars, "Hat Spin", 1.7f, (t, s) =>
                P(hatSpin: Turn(720f, t), hatLift: 0.4f * Arc(t), hatTip: 20f * Mathf.Sin(4f * Mathf.PI * t) * Arc(t))).WithHat(),

            /// <summary>
            /// 6d: the head wobbles like a bobblehead, dying away, the body wobbling under it; the hat alone carries the
            /// springy pop (the head itself doesn't pop: that stretched the body into a pill)
            /// </summary>
            new GhostMove(GhostAction.SeeingStars, "Bobble Head", 1.8f, (t, s) =>
            {
                float pop = Hold(t, .08f, .3f);
                float wobble = Wave(t, 4) * (1f - 0.6f * t);
                return P(headRoll: 35f * wobble, roll: 6f * wobble, hatLift: 0.9f * pop * (1f + 0.3f * Wave(t, 4)));
            }),

            /// <summary>7c: a nervous double check: looks back over one shoulder, then over the other, the head leading</summary>
            new GhostMove(GhostAction.TreasureHold, "Check Behind", 2.0f, (t, s) =>
                P(yaw: s * 100f * (Bump(t, .05f, .45f) - Bump(t, .5f, .9f)),
                    headYaw: s * 60f * (Bump(t, .02f, .42f) - Bump(t, .47f, .87f)))),

            /// <summary>8a: leaps up stretched, lands by 85%, then squashes on landing</summary>
            new GhostMove(GhostAction.JumpScare, "Leap", 1.5f, (t, s) =>
            {
                float air = Arc(Span(t, 0f, .85f));
                return P(lift: 2.5f * air, tall: 1f + 0.15f * air - 0.12f * Land(t), wide: 1f + 0.12f * Land(t),
                    tailUp: 60f * air);
            }),

            /// <summary>8c: sinks and squashes down into the seat to hide, peeks up and looks round (50-70%), ducks again</summary>
            new GhostMove(GhostAction.JumpScare, "Hide", 2.5f, (t, s) =>
            {
                float h = Hold(t, .12f, .25f);
                float peek = Window(t, .5f, .7f, .3f, .3f);
                return P(lift: -1.1f * h + 0.45f * peek, tall: 1f - 0.55f * h, headYaw: 25f * Wave(Span(t, .5f, .7f), 2));
            }),

            /// <summary>9d: slumps over and snores, with floating z letters</summary>
            new GhostMove(GhostAction.Bored, "Nap", 2.5f, (t, s) =>
            {
                // The body slumps, the head a beat later, both settling with a little nod; two slow breaths, the head
                // bobbing on each, and a start as it wakes
                float body = Hold(t, .15f, .15f);
                float head = In(t, .05f, .22f) * (1f - In(t, .82f, .97f));
                float settle = Bump(t, .15f, .32f);
                float breathe = Mathf.Sin(4f * Mathf.PI * Span(t, .25f, .85f)) * Window(t, .25f, .85f, .2f, .2f);
                float wake = Bump(t, .84f, 1f);
                return P(pitch: 30f * body + 4f * settle, headPitch: 40f * head + 8f * Bump(t, .2f, .4f) + 6f * breathe,
                    headRoll: 8f * head, tall: 1f + 0.06f * breathe + 0.05f * wake, lift: 0.12f * wake);
            }, false, GhostExtra.Zzz),

            /// <summary>10b: leans side to side with the hands waggling by the tail, the tail wagging (hand clip)</summary>
            Clip(GhostAction.Taunt, "10b", "Bum Wiggle", 2.2f, (t, s) =>
                P(roll: -15f * Window(t, .15f, .85f, .3f, .3f) * Swing(t, .27f, .3f), tailWag: 60f * Wave(t, 4),
                    headRoll: 5f * Window(t, .15f, .85f, .3f, .3f) * Swing(t, .3f, .3f))),

            /// <summary>11a: a big wave with one hand high overhead, the body swaying with it (hand clip)</summary>
            new GhostMove(GhostAction.BigWave, "Overhead Wave", 2.2f, (t, s) =>
                P(roll: 6f * Wave(t, 2), headRoll: -4f * Wave(Span(t, .06f, 1f), 2)), false, GhostExtra.None, "GE_11a_OverheadWave"),

            /// <summary>12b: spins all the way round with a little hop</summary>
            new GhostMove(GhostAction.HatShowOff, "Spin Round", 1.7f, (t, s) =>
                P(yaw: Turn(360f, t), lift: 0.25f * Arc(t))),

            /// <summary>
            /// 12c: the hat jumps up high and does a full flip at the top of its arc (30-60%), quick, so its open
            /// underside is seen only for a moment
            /// </summary>
            new GhostMove(GhostAction.HatShowOff, "Hat Flip", 1.8f, (t, s) =>
            {
                // A dip and a pop tosses it (0-30%), the head watching it up and over; a squash as it lands back (82-97%)
                float toss = -0.12f * Bump(t, 0f, .14f) + 0.15f * Bump(t, .1f, .3f);
                float catchIt = Bump(t, .82f, .97f);
                return P(hatLift: 1.6f * Arc(Span(t, .08f, .9f)), hatTip: Turn(360f, Span(t, .25f, .65f)), lift: toss,
                    headPitch: -15f * Window(t, .1f, .85f, .3f, .3f), tall: 1f - 0.07f * catchIt, wide: 1f + 0.05f * catchIt);
            }).WithHat(),

            /// <summary>13a: fades in from a thin wisp, then shakes like a wet dog, the body bulging and the hat tipping with each shake</summary>
            new GhostMove(GhostAction.Materialise, "Wisp", 2.2f, (t, s) =>
            {
                // 0..1 over the first 60%: fade in and fill out
                float a = Smooth(Span(t, 0f, .6f));
                // The shake over the last 40%, dying out over the last 10%
                float shake = Wave(Span(t, .6f, 1f), 4) * (1f - In(t, .9f, 1f));
                return P(fade: 1f - a, hatFade: 1f - a, tall: 0.4f + 0.6f * a, roll: 25f * shake,
                    wide: 1f + 0.08f * shake, hatTip: 12f * shake);
            }, true),

            /// <summary>13c: drops in from above, squashes on landing and wags its tail</summary>
            new GhostMove(GhostAction.Materialise, "Drop In", 1.7f, (t, s) =>
            {
                // Hidden only at the very first instant, then falls in
                float hidden = t <= 0f ? 1f : 0f;
                // Falls with gravity over the first 45%, gathering speed into the ground (no slowing before it lands),
                // the tail streaming up; squashes over 45-62%, a little rebound hop over 62-80%, then settles
                float u = Span(t, 0f, .45f);
                float b = Mathf.Sin(Mathf.PI * Span(t, .45f, .62f));
                float rebound = Bump(t, .62f, .8f);
                return P(lift: 4f * (1f - u * u) + 0.25f * rebound, tall: 1f - 0.3f * b + 0.06f * rebound,
                    wide: 1f + 0.25f * b, tailUp: 35f * Bump(t, 0f, .5f) + 30f * Wave(Span(t, .5f, 1f), 2),
                    fade: hidden, hatFade: hidden, hatLift: 0.25f * Bump(t, .4f, .6f));
            }, true),

            /// <summary>14a: both hands stretch up overhead, then wide in a Y, the body standing tall and leaning back (hand clip)</summary>
            new GhostMove(GhostAction.WarmUp, "Big Stretch", 2.5f, (t, s) =>
            {
                float h = Hold(t, .25f, .3f);
                float head = Hold(Span(t, .06f, 1f), .28f, .3f);
                float tremble = Mathf.Sin(2f * Mathf.PI * 14f * t) * Window(t, .35f, .65f, .3f, .3f);
                float settle = Bump(t, .74f, .96f);
                return P(tall: 1f + 0.15f * h - 0.05f * settle, wide: 1f + 0.04f * settle, pitch: -8f * h + 3f * settle,
                    headPitch: -15f * head, roll: 1.5f * tremble);
            }, false, GhostExtra.None, "GE_14a_BigStretch"),

            /// <summary>14b: rolls its head round slowly like loosening a stiff neck</summary>
            new GhostMove(GhostAction.WarmUp, "Neck Roll", 2.2f, (t, s) =>
            {
                float e = Hold(t, .1f, .1f);
                return P(headRoll: 30f * Mathf.Sin(2f * Mathf.PI * t) * e,
                    headPitch: 25f * (1f - Mathf.Cos(2f * Mathf.PI * t)) * 0.5f * e, roll: 12f * Wave(t, 2));
            }),

            /// <summary>15a: two big bounces, the second higher, each stretching up and squashing once it lands, then a lunge forward ("Go")</summary>
            new GhostMove(GhostAction.RevBounce, "Bounce", 1.8f, (t, s) =>
            {
                // In the air over 0-33% and 42-72%; on the ground (squashing) over 33-42% and 72-80%; the lunge over 80-100%
                float hop1 = Arc(Span(t, 0f, .33f)), hop2 = Arc(Span(t, .42f, .72f));
                float land1 = Bump(t, .33f, .42f), land2 = Bump(t, .72f, .8f), lunge = Bump(t, .8f, 1f);
                return P(lift: 0.9f * hop1 + 1.4f * hop2, tall: 1f + 0.12f * hop1 + 0.18f * hop2 - 0.15f * land1 - 0.15f * land2,
                    wide: 1f + 0.15f * land1 + 0.15f * land2, pitch: 30f * lunge, push: 0.6f * lunge);
            }),

            /// <summary>15b: rocks side to side</summary>
            new GhostMove(GhostAction.RevBounce, "Rock", 1.5f, (t, s) =>
                P(roll: 26f * Wave(t, 3))),

            /// <summary>18a: sinks down and fades out, then pops back with a little overshoot</summary>
            new GhostMove(GhostAction.FadeAway, "Sink", 2.5f, (t, s) =>
            {
                // 1 while gone: out over the first 40%, hidden to 75%, back by the end
                float k = Smooth(Span(t, 0f, .4f)) - Smooth(Span(t, .75f, 1f));
                float pop = 0.1f * Mathf.Sin(Mathf.PI * Span(t, .75f, 1f));
                return P(lift: -0.6f * k, tall: 1f - 0.2f * k + pop, fade: k, hatFade: k);
            }),

            /// <summary>18b: the body fades away and the hat drops and bounces, then it all comes back</summary>
            new GhostMove(GhostAction.FadeAway, "Hat Left Behind", 2.5f, (t, s) =>
            {
                // Body gone by 30%, back over the last 20%
                float k = Smooth(Span(t, 0f, .3f)) - Smooth(Span(t, .8f, 1f));
                // The hat drops over 45-55%, bounces, and goes back over the last 20%
                float hat = -0.6f * Smooth(Span(t, .45f, .55f)) + 0.08f * Mathf.Sin(Mathf.PI * Span(t, .55f, .7f));
                hat *= 1f - Smooth(Span(t, .8f, 1f));
                return P(fade: k, hatLift: hat);
            }).WithHat(),

            /// <summary>18c: a gust blows it away, then it drops back in and squashes</summary>
            new GhostMove(GhostAction.FadeAway, "Blown Away", 2.5f, (t, s) =>
            {
                // The gust, eased to nothing while hidden between 45% and 80%
                float u = Mathf.Clamp01(t / .45f);
                float w = 1f - Smooth(Span(t, .45f, .8f));
                float shift = 6f * u * u * w;
                // Leans with the wind: the gust blows it to its right (+shift), so it leans right too
                float roll = 25f * Smooth(Span(t, 0f, .15f)) * w;
                float lift = 0.8f * u * w;
                // Gone from 45% to 80%, then the drop in
                float fade = Smooth(Span(t, .3f, .45f)) * (1f - Smooth(Span(t, .8f, .84f)));
                lift += 3f * (1f - Smooth(Span(t, .8f, .92f))) * (t >= .8f ? 1f : 0f);
                float b = Mathf.Sin(Mathf.PI * Span(t, .92f, 1f));
                return P(lift: lift, shift: shift, roll: roll, tall: 1f - 0.3f * b, wide: 1f + 0.25f * b,
                    fade: fade, hatFade: fade);
            }),

            /// <summary>20a: slowly turns to look back over its shoulder, then snaps round</summary>
            new GhostMove(GhostAction.SideEye, "Look Back", 2.2f, (t, s) =>
            {
                float h = Hold(t, .35f, .1f);
                return P(yaw: s * 45f * h, headYaw: s * 60f * h);
            }),

            /// <summary>20b: a quick glance to the side, then a hop round for a proper look</summary>
            new GhostMove(GhostAction.SideEye, "Double Take", 2.1f, (t, s) =>
            {
                float glance = s * 50f * Arc(Mathf.Clamp01(t / .2f));
                float h = Hold(Span(t, .45f, .85f), .3f, .3f);
                return P(yaw: s * 100f * h, headYaw: glance + s * 60f * h, lift: 0.2f * Arc(Span(t, .45f, .6f)));
            }),

            /// <summary>
            /// 22b: points down at its tail with its right hand out past its side and waves overhead, turning toward the
            /// pointing hand and looking down at its tail, leaning that way (hand clip)
            /// </summary>
            Clip(GhostAction.Raspberry, "22b", "Tail Point", 1.8f, (t, s) =>
            {
                float k = Window(t, .15f, .8f, .25f, .25f);
                return P(yaw: 35f * k, headYaw: 40f * k, headPitch: 20f * k, roll: 15f * k, headRoll: 10f * k);
            }),

            /// <summary>24b: cracks its neck one way, then the other, with a small hop at each</summary>
            new GhostMove(GhostAction.KnuckleCrack, "Neck Crack", 2.0f, (t, s) =>
            {
                // Tilts to -40 over 8-22%, to +40 over 42-56%, then back to 0 over 75-100%; a small hop and a stretch as
                // each one cracks, the body leaning a little the other way
                float roll = -40f * Smooth(Span(t, .08f, .22f)) + 80f * Smooth(Span(t, .42f, .56f))
                    - 40f * Smooth(Span(t, .75f, 1f));
                float crack1 = Bump(t, .16f, .3f), crack2 = Bump(t, .5f, .64f);
                return P(headRoll: roll, lift: 0.15f * (crack1 + crack2), tall: 1f + 0.05f * (crack1 + crack2),
                    roll: -0.12f * roll);
            }),

            // ---- Hand clip versions (GhostEmotes.fbx; the tables are tools/ghost-clips/clips.py). Yaw, Roll and
            // HeadRoll here: + is the ghost's right

            /// <summary>1b: holds the parcel overhead and shakes it side to side, leaning with it</summary>
            Clip(GhostAction.Cackle, "1b", "Parcel Shake", 2.1f, (t, s) =>
                P(roll: -10f * Window(t, .12f, .86f, .3f, .3f) * Swing(t, .27f, .3f))).Holding(GhostProp.Parcel),

            /// <summary>1d: spins the parcel on one raised finger, leaning away from it</summary>
            Clip(GhostAction.Cackle, "1d", "Parcel Spin", 2.2f, (t, s) =>
                P(roll: -8f * Hold(t, .2f, .2f))).Holding(GhostProp.ParcelSpin),

            /// <summary>2b: flails both arms overhead, bobbing</summary>
            Clip(GhostAction.FistShake, "2b", "Arm Flail", 1.7f, (t, s) =>
                P(lift: 0.1f * Hops(Span(t, .1f, .8f), 4))),

            /// <summary>
            /// 2c: throws its hat down to its right: the hat hops up as the hand grabs it (30-48%), then flies out past
            /// its right side and falls well below the shoulder, tumbling backwards (45-66%), and is gone by 68%; it goes
            /// back on while out of sight (68-78%) and fades back in by 95%. It tumbles crown towards the camera, never
            /// far enough for its open underside to face it
            /// </summary>
            Clip(GhostAction.FistShake, "2c", "Hat Throw", 1.7f, (t, s) =>
            {
                float back = 1f - In(t, .68f, .78f);
                return P(roll: 15f * In(t, .4f, .55f) * (1f - In(t, .7f, .95f)), lift: 0.15f * Bump(t, .4f, .6f),
                    hatShift: 1.4f * In(t, .45f, .6f) * back,
                    hatLift: 0.4f * Bump(t, .3f, .48f) - 2.2f * In(t, .48f, .64f) * back,
                    hatTip: -(60f * In(t, .45f, .6f) + 60f * In(t, .55f, .66f)) * back,
                    hatFade: In(t, .63f, .68f) * (1f - In(t, .8f, .95f)));
            }).WithHat(),

            /// <summary>2d: lunges forward over the handlebars, the tail kicking up, grabbing at the air out past both sides</summary>
            Clip(GhostAction.FistShake, "2d", "Lunge Grab", 1.8f, (t, s) =>
            {
                float k = In(t, .1f, .5f) * (1f - In(t, .6f, .9f));
                return P(pitch: 35f * k, push: 0.4f * k, lift: 0.15f * k, tailUp: 50f * k);
            }),

            /// <summary>
            /// 3a: a sweeping bow with a flourish of the hand, turned toward its right where the hand sweeps out past its
            /// side, so an eye shows from behind
            /// </summary>
            Clip(GhostAction.DeliveryFlourish, "3a", "Sweeping Bow", 2.2f, (t, s) =>
            {
                float k = Window(t, .1f, .95f, .3f, .3f);
                return P(pitch: 35f * In(t, .4f, .7f) * (1f - In(t, .75f, .95f)), roll: 6f * k, yaw: 30f * k, headYaw: 30f * k);
            }),

            /// <summary>3b: a fist high in the air with a big stretched hop that pops the hat, leaning toward the fist</summary>
            Clip(GhostAction.DeliveryFlourish, "3b", "High Fist", 1.7f, (t, s) =>
            {
                float hop = Bump(t, .2f, .45f);
                return P(lift: 0.6f * hop, tall: 1f + 0.12f * hop, hatLift: 0.5f * hop,
                    roll: 10f * Window(t, .15f, .8f, .2f, .2f));
            }),

            /// <summary>3c: lifts its hat high, leaning back</summary>
            Clip(GhostAction.DeliveryFlourish, "3c", "Hat Lift", 2.1f, (t, s) =>
                P(pitch: -10f * In(t, .3f, .5f) * (1f - In(t, .65f, .9f)),
                    hatLift: 2.5f * In(t, .2f, .6f) * (1f - In(t, .6f, .8f)))).WithHat(),

            /// <summary>3d: brushes its hands off, done, with a shrug (a hop and a lean) on each brush</summary>
            Clip(GhostAction.DeliveryFlourish, "3d", "Brush Off", 2.1f, (t, s) =>
            {
                float brushes = Bump(t, .11f, .29f) + Bump(t, .31f, .49f);
                float late = Bump(t, .13f, .31f) + Bump(t, .33f, .51f);
                return P(lift: 0.15f * brushes, roll: 10f * brushes, headRoll: -5f * late,
                    headPitch: -8f * Window(t, .55f, .95f, .3f, .3f));
            }),

            /// <summary>
            /// 4a: clamps its hat on, hunched forward, buffeted. A dizzy one (after a hard bump), not a boost one: a hand on
            /// the head vanished under the boost's purple tint
            /// </summary>
            Clip(GhostAction.SeeingStars, "4a", "Hat Clamp", 1.7f, (t, s) =>
                P(pitch: 8f * Hold(t, .2f, .2f), roll: 8f * Wave(t, 3))).WithHat(),

            /// <summary>4b: arms out like a plane, banking (left hand up at 30%, right at 50%)</summary>
            Clip(GhostAction.HoldYourHat, "4b", "Plane Arms", 2.1f, (t, s) =>
                P(roll: 30f * Window(t, .1f, .85f, .25f, .3f) * Swing(t, .3f, .4f))),

            /// <summary>4c: one fist forward like a flying superhero, stretched out forward, the tail streaming up behind</summary>
            Clip(GhostAction.HoldYourHat, "4c", "Superhero", 2.0f, (t, s) =>
            {
                float k = In(t, .15f, .3f) * (1f - In(t, .8f, 1f));
                return P(pitch: 30f * k, lift: 0.35f * k, push: 0.3f * k, tailUp: 60f * k);
            }),

            /// <summary>5a: both arms up, bouncing</summary>
            Clip(GhostAction.Wheee, "5a", "Arms Up", 2.1f, (t, s) =>
                P(lift: 0.15f * Hops(t, 3), tailUp: 25f * Hold(t, .2f, .25f))),

            /// <summary>5c: a starfish jump, hands spread out wide at the sides, body wide, hat and tail up, squashing on landing</summary>
            Clip(GhostAction.Wheee, "5c", "Starfish", 1.7f, (t, s) =>
            {
                float up = In(t, .12f, .3f) * (1f - In(t, .6f, .85f));
                return P(lift: 0.5f * up, tall: 1f + 0.08f * up - 0.12f * Land(t), wide: 1f + 0.15f * up + 0.1f * Land(t),
                    hatLift: 0.4f * up, tailUp: 40f * up);
            }),

            /// <summary>7a: holds the parcel overhead and sways it slowly, leaning with it (to its left at 30% and 66%, right at 48%)</summary>
            Clip(GhostAction.TreasureHold, "7a", "Parcel Overhead", 2.2f, (t, s) =>
                P(roll: -6f * Window(t, .15f, .8f, .3f, .3f) * Swing(t, .3f, .36f))).Holding(GhostProp.Parcel),

            /// <summary>7b: hugs the parcel, twisting side to side</summary>
            Clip(GhostAction.TreasureHold, "7b", "Parcel Hug", 2.5f, (t, s) =>
                P(yaw: s * 25f * Wave(Span(t, .15f, .65f), 2))).Holding(GhostProp.Parcel),

            /// <summary>7d: presents the parcel out to its left, then over to its right, turning with it</summary>
            Clip(GhostAction.TreasureHold, "7d", "Presenting", 2.5f, (t, s) =>
                P(yaw: -30f * In(t, .15f, .5f) + 60f * In(t, .5f, .8f) - 30f * In(t, .92f, 1f))).Holding(GhostProp.Parcel),

            /// <summary>8b: pops up, the hat flies off and it grabs it back</summary>
            Clip(GhostAction.JumpScare, "8b", "Hat Grab", 2.0f, (t, s) =>
                P(lift: 0.6f * In(t, 0f, .2f) * (1f - In(t, .2f, .6f)),
                    hatLift: 1.5f * In(t, 0f, .25f) * (1f - In(t, .4f, .8f)))).WithHat(),

            /// <summary>9a: a big stretch up, leaning back, then slumps</summary>
            Clip(GhostAction.Bored, "9a", "Big Stretch Up", 2.5f, (t, s) =>
                P(pitch: -10f * In(t, .2f, .55f) + 25f * In(t, .7f, .85f) - 15f * In(t, .85f, 1f))),

            /// <summary>9b: slumps over to its right, swaying, arms dangling</summary>
            Clip(GhostAction.Bored, "9b", "Slump Over", 2.5f, (t, s) =>
            {
                float k = In(t, .15f, .4f) * (1f - In(t, .85f, 1f));
                return P(roll: k * (25f + 4f * Mathf.Sin(6f * Mathf.PI * t)));
            }),

            /// <summary>9c: turns round to the camera and shrugs</summary>
            Clip(GhostAction.Bored, "9c", "Shrug", 2.5f, (t, s) => Round(t, s, .2f, .85f)),

            /// <summary>10a: turns round to the camera and waggles its hands out past its ears, head bobbing</summary>
            Clip(GhostAction.Taunt, "10a", "Ear Waggle", 2.2f, (t, s) =>
            {
                GhostPose pose = Round(t, s, .15f, .85f);
                pose.HeadRoll = s * 8f * Wave(t, 4);
                return pose;
            }),

            /// <summary>10c: points back past its right shoulder, turning that way and looking round where it points</summary>
            Clip(GhostAction.Taunt, "10c", "Point Back", 2.1f, (t, s) =>
            {
                float k = Window(t, .15f, .8f, .25f, .25f);
                return P(yaw: 45f * k, roll: 8f * k, headYaw: 50f * k);
            }),

            /// <summary>10d: beckons "come at me" with both hands out past its sides, leaning in, head cocked</summary>
            Clip(GhostAction.Taunt, "10d", "Come At Me", 2.5f, (t, s) =>
            {
                float k = Window(t, .15f, .9f, .2f, .2f);
                return P(pitch: 10f * k, headRoll: 12f * k);
            }),

            /// <summary>11b: turns round to the camera and waves</summary>
            Clip(GhostAction.BigWave, "11b", "Turn And Wave", 2.5f, (t, s) => Round(t, s, .2f, .85f)),

            /// <summary>
            /// 11c: reaches up high and back for a high five with its right hand, turning and rising towards it, the face
            /// peeking round and up at it, and hops on the slap (36-50%)
            /// </summary>
            Clip(GhostAction.BigWave, "11c", "High Five", 1.5f, (t, s) =>
            {
                float k = Window(t, .15f, .7f, .3f, .3f);
                return P(pitch: -10f * k, roll: 10f * k, yaw: 25f * k, headYaw: 45f * k, headPitch: -25f * k,
                    lift: 0.2f * k + 0.45f * Bump(t, .36f, .5f));
            }),

            /// <summary>
            /// 12a: twirls its hat round on one finger out past its right side, at the horns' height (the lobby camera
            /// leaves little room over the head): the hat hops up off the head, out to the hand, and back
            /// </summary>
            Clip(GhostAction.HatShowOff, "12a", "Hat Twirl", 2.5f, (t, s) =>
            {
                float out_ = In(t, .2f, .35f) * (1f - In(t, .7f, .85f));
                return P(hatLift: 0.7f * out_ + 0.5f * (Bump(t, .18f, .38f) + Bump(t, .67f, .87f)), hatShift: 2.3f * out_,
                    hatSpin: Turn(720f, Span(t, .2f, .75f)));
            }).WithHat(),

            /// <summary>
            /// 13b: pops up out of the seat (fading in over the first 8%, up and full height by 15%) into a hop and a
            /// "ta da", arms up
            /// </summary>
            Clip(GhostAction.Materialise, "13b", "Ta Da", 2.5f, (t, s) =>
            {
                float a = In(t, 0f, .15f);
                float hop = Bump(t, .12f, .32f);
                float hidden = 1f - In(t, 0f, .08f);
                return P(lift: -1.1f * (1f - a) + 0.35f * hop, tall: 1f - 0.35f * (1f - a) + 0.12f * hop,
                    fade: hidden, hatFade: hidden);
            }, true),

            /// <summary>14c: shadow boxes high punches, twisting to each (left at 10%, right at 22%, and on)</summary>
            Clip(GhostAction.WarmUp, "14c", "Shadow Box", 2.2f, (t, s) =>
                P(yaw: -12f * Window(t, .03f, .8f, .1f, .15f) * Swing(t, .1f, .24f))),

            /// <summary>15c: raises a hand like a race starter and chops it down at 36% (go), the body lunging with the chop</summary>
            Clip(GhostAction.RevBounce, "15c", "Race Starter", 2.2f, (t, s) =>
                P(pitch: 15f * In(t, .32f, .4f) * (1f - In(t, .5f, .75f)))),

            /// <summary>
            /// 19a: hunches over rubbing its hands, the shoulders hunched up and jiggling with each stroke, turned a little
            /// to its left so an eye shows
            /// </summary>
            Clip(GhostAction.Scheme, "19a", "Hand Rub", 2.0f, (t, s) =>
            {
                float k = Window(t, .1f, .85f, .2f, .2f);
                // The rub strokes in the clip: one every 0.1 of the move from 0.16 (apart, together, apart...)
                float jiggle = Mathf.Sin(2f * Mathf.PI * (t - .16f) / .2f);
                return P(pitch: 20f * k, tall: 1f - 0.12f * k, wide: 1f + 0.1f * k, roll: 5f * k * jiggle,
                    yaw: -25f * k, headYaw: -30f * k);
            }),

            /// <summary>19b: turns round to the camera rubbing its hands slyly</summary>
            Clip(GhostAction.Scheme, "19b", "Sly Rub", 2.5f, (t, s) => Round(t, s, .2f, .9f)),

            /// <summary>19c: taps its fingertips together above its head from wide, slowly: excellent, leaning in slyly, head tilting</summary>
            Clip(GhostAction.Scheme, "19c", "Excellent", 2.5f, (t, s) =>
                P(pitch: 12f * Window(t, .1f, .92f, .2f, .2f), headRoll: 10f * Wave(t, 2))),

            /// <summary>20c: hugs the parcel tight to its chest and hunches away to its left, looking warily back over the other shoulder</summary>
            Clip(GhostAction.SideEye, "20c", "Parcel Clutch", 2.5f, (t, s) =>
            {
                float k = In(t, .3f, .45f) * (1f - In(t, .7f, .85f));
                return P(yaw: -35f * k, roll: -15f * k, pitch: 12f * k, headYaw: 40f * k);
            }).Holding(GhostProp.Parcel),

            /// <summary>21a: a drum solo in the air, each stroke splayed out to its own side, bobbing on the strokes</summary>
            Clip(GhostAction.Impatient, "21a", "Drum Solo", 2.2f, (t, s) =>
                P(lift: 0.15f * Hops(Span(t, .1f, .9f), 6), headRoll: 5f * Wave(Span(t, .1f, .9f), 3))),

            /// <summary>21b: checks the watch on its left wrist, turning to its left and looking down at it, head tilted</summary>
            Clip(GhostAction.Impatient, "21b", "Watch Check", 2.5f, (t, s) =>
            {
                float k = Window(t, .15f, .75f, .25f, .25f);
                return P(yaw: -20f * k, headYaw: -45f * k, headPitch: 12f * k, headRoll: -10f * k);
            }),

            /// <summary>21c: a big yawn, one hand stretching up, stretching tall and back, head tipped far back</summary>
            Clip(GhostAction.Impatient, "21c", "Big Yawn", 2.5f, (t, s) =>
            {
                float k = In(t, .1f, .45f) * (1f - In(t, .45f, .6f));
                return P(pitch: -12f * k, headPitch: -40f * k, tall: 1f + 0.12f * k);
            }),

            /// <summary>22a: turns round with its thumbs in its ears, fingers waggling</summary>
            Clip(GhostAction.Raspberry, "22a", "Thumbs In Ears", 2.0f, (t, s) => Round(t, s, .12f, .9f)),

            /// <summary>23a: admires itself, leaning back</summary>
            Clip(GhostAction.MirrorCheck, "23a", "Admire", 2.5f, (t, s) =>
                P(pitch: -8f * Window(t, .15f, .85f, .2f, .2f))),

            /// <summary>23b: turns to its left to look in the hand mirror held out there, the face peeking round at it, preening</summary>
            Clip(GhostAction.MirrorCheck, "23b", "Hand Mirror", 2.5f, (t, s) =>
            {
                float k = Window(t, .15f, .85f, .2f, .2f);
                return P(yaw: -25f * k, headYaw: -50f * k, roll: -6f * k, headRoll: 15f * k * Wave(Span(t, .3f, .75f), 2));
            }),

            /// <summary>24a: laces its fingers overhead and pushes up, three pops each lifting and stretching it and bumping the hat, then pushes out to the sides</summary>
            Clip(GhostAction.KnuckleCrack, "24a", "Lace And Push", 2.5f, (t, s) =>
            {
                float cracks = Bump(t, .35f, .45f) + Bump(t, .49f, .59f) + Bump(t, .63f, .73f);
                return P(lift: 0.15f * cracks, tall: 1f + 0.1f * cracks, hatLift: 0.2f * cracks,
                    wide: 1f + 0.08f * Bump(t, .72f, .92f));
            }),

            /// <summary>16a: holds the crown up overhead (the crown: GhostProps)</summary>
            Clip(GhostAction.Victory, "16a", "Crown Overhead", 2.5f, (t, s) =>
            {
                // Stands tall as the crown goes up, looking up at it, swaying slowly and bobbing; settles as it comes down
                float k = Window(t, .1f, .9f, .25f, .25f);
                float settle = Bump(t, .86f, 1f);
                return P(tall: 1f + 0.08f * k - 0.04f * settle, wide: 1f + 0.03f * settle,
                    headPitch: -12f * Window(t, .14f, .9f, .25f, .3f), roll: 5f * Wave(Span(t, .15f, .85f), 2),
                    headRoll: -3f * Wave(Span(t, .2f, .9f), 2), lift: 0.08f * Hops(Span(t, .2f, .8f), 2));
            }).Holding(GhostProp.Crown, .15f, .85f),

            /// <summary>16b: pumps its arms in a dance, bouncing and swaying</summary>
            Clip(GhostAction.Victory, "16b", "Arm Pump Dance", 2.5f, (t, s) =>
                P(lift: 0.12f * Hops(Span(t, .1f, .9f), 5), roll: 6f * Wave(Span(t, .1f, .9f), 3),
                    headRoll: -4f * Wave(Span(t, .13f, .93f), 3))),

            /// <summary>16c: spins round with its arms out wide</summary>
            Clip(GhostAction.Victory, "16c", "Arms Out Spin", 2.5f, (t, s) =>
                P(yaw: Turn(360f, Span(t, .15f, .85f)), lift: 0.2f * Arc(t))),

            /// <summary>16d: raises the roof, bobbing on each push</summary>
            Clip(GhostAction.Victory, "16d", "Raise The Roof", 2.5f, (t, s) =>
                P(lift: 0.1f * Hops(Span(t, .15f, .8f), 4))),

            /// <summary>17a: pounds its fists, hopping on each</summary>
            Clip(GhostAction.Tantrum, "17a", "Fist Pound", 2.5f, (t, s) =>
                P(lift: 0.12f * Hops(Span(t, .12f, .9f), 5), pitch: 6f * Window(t, .1f, .92f, .2f, .2f))),

            /// <summary>17b: flops over backwards, arms splayed, and gets up</summary>
            Clip(GhostAction.Tantrum, "17b", "Flop Back", 2.5f, (t, s) =>
                P(pitch: -35f * In(t, .15f, .5f) * (1f - In(t, .8f, 1f)))),

            /// <summary>
            /// 17c: sobs with its face in its hands, leaning in, the hat kept on top (not tipped forward like Nap), shoulders
            /// heaving big and slow, bobbing on each sob, with a shudder
            /// </summary>
            Clip(GhostAction.Tantrum, "17c", "Sob", 2.5f, (t, s) =>
            {
                float k = Window(t, .2f, .85f, .15f, .2f);
                float heave = Mathf.Sin(2f * Mathf.PI * (t - .2f) / .25f);
                return P(tall: 1f + 0.15f * k * heave, wide: 1f - 0.06f * k * heave, pitch: 20f * k, headPitch: 10f * k,
                    lift: 0.2f * k * Mathf.Max(0f, heave), roll: 5f * k * Mathf.Sin(2f * Mathf.PI * (t - .2f) / .125f));
            }),

            /// <summary>25a: polishes the crown held out at its side (the crown: GhostProps)</summary>
            Clip(GhostAction.CrownPolish, "25a", "Polish", 2.5f, (t, s) =>
            {
                // Leans and looks to its left at the crown held out there, jiggling with the rub, and settles after
                float k = Window(t, .12f, .82f, .25f, .25f);
                float rub = Mathf.Sin(2f * Mathf.PI * 3f * 2.5f * t) * Window(t, .25f, .75f, .25f, .25f);
                float settle = Bump(t, .82f, .98f);
                return P(roll: -6f * k + 1.5f * rub, headYaw: -20f * k, headPitch: 10f * k, headRoll: -6f * k,
                    tall: 1f - 0.03f * settle);
            }).Holding(GhostProp.CrownLeft, .15f, .78f),

            // ---- A wall hit's sway (GhostAction.WallBump): short reactions, not emotes, about a second each. They turn
            // to the side picked; PlayerEmotes plays them smaller for a softer hit (GhostEmotes.Play's strength)

            /// <summary>
            /// 26a: knocked back by the hit, squashing, then sways side to side, dying away, the head swaying a beat
            /// behind the body
            /// </summary>
            new GhostMove(GhostAction.WallBump, "Wobble", 1.0f, (t, s) =>
            {
                float hit = Bump(t, 0f, .2f);
                float sway = Ring(t, 1.0f, 2.2f, 3f);
                float late = Ring(Span(t, .07f, 1f), 0.93f, 2.2f, 3f);
                return P(roll: s * 22f * sway, headRoll: -s * 14f * late, yaw: s * 8f * sway, pitch: -10f * hit,
                    tall: 1f - 0.1f * hit, wide: 1f + 0.1f * hit, hatTip: -10f * hit);
            }),

            /// <summary>
            /// 26b: a bonk: the body squashes and the hat hops, then the head wobbles like a bobblehead, dying away, the
            /// body rocking against it
            /// </summary>
            new GhostMove(GhostAction.WallBump, "Knocked Silly", 1.2f, (t, s) =>
            {
                float hit = Bump(t, 0f, .16f);
                float wobble = Ring(t, 1.2f, 2.6f, 2.5f);
                return P(headRoll: s * 28f * wobble, headYaw: s * 12f * Ring(t, 1.2f, 1.3f, 2.5f), roll: -s * 8f * wobble,
                    tall: 1f - 0.12f * hit, wide: 1f + 0.1f * hit, lift: -0.1f * hit, hatLift: 0.35f * Bump(t, .02f, .3f));
            }),

            // ---- The driving moves: short ones that come by themselves while the ghost just drives (PlayerEmotes,
            // DrivingEmoteRules). Side s is the way they lean or look: +1 its right (the turn's, the rival's or the
            // parcel's side). They read from behind with the body, the head turned round past the shoulder and the hat;
            // a few borrow another action's hand clip (their names stay their own)

            /// <summary>5d (a Wheee): clamps its hat on as it flies, tucked forward, the tail streaming (4a's hand clip)</summary>
            new GhostMove(GhostAction.Wheee, "Hold On", 1.7f, (t, s) =>
            {
                float k = Hold(t, .15f, .3f);
                return P(pitch: 15f * k, lift: 0.15f * k, tailUp: 45f * k, roll: 6f * Wave(t, 2));
            }, false, GhostExtra.None, "GE_4a_HatClamp").WithHat(),

            /// <summary>27a: leans hard into the turn, the head leading and looking into it, the tail swinging out</summary>
            new GhostMove(GhostAction.TurnLean, "Lean In", 1.2f, (t, s) =>
            {
                float k = Hold(t, .25f, .35f);
                float head = Hold(Span(t, 0f, .9f), .2f, .35f);
                return P(roll: s * 24f * k, shift: s * 0.12f * k, headRoll: s * 10f * head, headYaw: s * 30f * head,
                    tailWag: -s * 35f * k);
            }),

            /// <summary>27b: carves through the turn tucked down low, leaning, the hat lagging out the other way</summary>
            new GhostMove(GhostAction.TurnLean, "Carve", 1.3f, (t, s) =>
            {
                float k = Hold(t, .2f, .3f);
                return P(roll: s * 30f * k, pitch: 12f * k, lift: -0.15f * k, tall: 1f - 0.08f * k, headRoll: -s * 8f * k,
                    hatShift: -s * 0.15f * k, hatTip: 10f * k, tailUp: 25f * k, tailWag: -s * 25f * k);
            }),

            /// <summary>27c: looks through the turn first, then the body follows it round in a lean</summary>
            new GhostMove(GhostAction.TurnLean, "Look Through", 1.1f, (t, s) =>
            {
                float head = Hold(t, .15f, .3f);
                float body = Hold(Span(t, .15f, 1f), .3f, .35f);
                return P(headYaw: s * 50f * head, headPitch: 8f * head, roll: s * 20f * body, yaw: s * 15f * body,
                    tailWag: -s * 30f * body);
            }),

            /// <summary>28a: a quick look back over the shoulder at the rival behind, the body turning with the head</summary>
            new GhostMove(GhostAction.LookBack, "Shoulder Check", 1.3f, (t, s) =>
            {
                float head = Hold(t, .2f, .3f);
                float body = Hold(Span(t, .08f, .95f), .25f, .3f);
                return P(yaw: s * 75f * body, headYaw: s * 55f * head, roll: -s * 6f * body);
            }),

            /// <summary>28b: a glance back, eyes front again, then turns right round to look, popping up in surprise</summary>
            new GhostMove(GhostAction.LookBack, "Who's That", 1.6f, (t, s) =>
            {
                float glance = Arc(Span(t, 0f, .25f));
                float look = Hold(Span(t, .4f, 1f), .25f, .3f);
                float pop = Bump(t, .4f, .62f);
                return P(yaw: s * (25f * glance + 100f * look), headYaw: s * (40f * glance + 60f * look),
                    lift: 0.3f * pop, tall: 1f + 0.08f * pop, hatLift: 0.35f * Bump(t, .42f, .7f));
            }),

            /// <summary>28c: the head whips round past the shoulder for a peek, the tail flicking, and back</summary>
            new GhostMove(GhostAction.LookBack, "Quick Peek", 1.0f, (t, s) =>
            {
                float k = Hold(t, .2f, .35f);
                return P(headYaw: s * 85f * k, yaw: s * 45f * k, headPitch: -10f * k, tailWag: s * 40f * Bump(t, .1f, .7f));
            }),

            /// <summary>29a: turns its head to the rival alongside and looks them up and down</summary>
            new GhostMove(GhostAction.SideGlance, "Side Look", 1.3f, (t, s) =>
            {
                float k = Hold(t, .2f, .3f);
                return P(headYaw: s * 70f * k, yaw: s * 30f * k, headPitch: 14f * Wave(Span(t, .2f, .75f), 1),
                    tailWag: -s * 20f * k);
            }),

            /// <summary>29b: looks across at the rival and gives two cheeky nods, the hat bobbing with them</summary>
            new GhostMove(GhostAction.SideGlance, "Cheeky Nod", 1.4f, (t, s) =>
            {
                float k = Hold(t, .18f, .25f);
                float nods = Hops(Span(t, .3f, .75f), 2);
                return P(yaw: s * 35f * k, headYaw: s * 55f * k, roll: s * 5f * k, headPitch: 18f * nods, lift: 0.08f * nods,
                    hatLift: 0.2f * nods);
            }),

            /// <summary>29c: leans over at the rival as if to bump them, then pulls back the other way: a feint</summary>
            new GhostMove(GhostAction.SideGlance, "Feint", 1.2f, (t, s) =>
            {
                float lean = Bump(t, .1f, .55f);
                float back = Bump(t, .5f, .9f);
                float look = Hold(t, .15f, .25f);
                return P(roll: s * (28f * lean - 8f * back), shift: s * (0.35f * lean - 0.1f * back), headYaw: s * 45f * look,
                    tailWag: -s * 30f * lean);
            }),

            /// <summary>30a: look, no hands! Both arms up on a long straight, bouncing, leaning back (5a's hand clip)</summary>
            new GhostMove(GhostAction.Cruise, "No Hands", 2.1f, (t, s) =>
            {
                float k = Hold(t, .2f, .25f);
                return P(lift: 0.12f * Hops(t, 3), pitch: -8f * k, tailUp: 30f * k);
            }, false, GhostExtra.None, "GE_5a_ArmsUp"),

            /// <summary>30b: a happy shimmy in the seat, the tail wagging and the hat bobbing</summary>
            new GhostMove(GhostAction.Cruise, "Happy Wiggle", 1.5f, (t, s) =>
            {
                float w = Mathf.Sin(2f * Mathf.PI * 3f * t) * Hold(t, .15f, .2f);
                return P(roll: s * 18f * w, headRoll: -s * 12f * w, tailWag: s * 50f * w, lift: 0.1f * Hops(t, 6),
                    hatLift: 0.15f * Hops(t, 6));
            }),

            /// <summary>30c: bops its head to a tune, swaying in time</summary>
            new GhostMove(GhostAction.Cruise, "Head Bop", 1.6f, (t, s) =>
            {
                float k = Hold(t, .12f, .15f);
                return P(headPitch: 20f * Hops(t, 4), roll: s * 8f * Mathf.Sin(2f * Mathf.PI * 2f * t) * k,
                    lift: 0.05f * Hops(t, 4), hatLift: 0.1f * Hops(Span(t, .03f, 1f), 4));
            }),

            /// <summary>30d: a lazy stretch on the straight, leaning back, as if it had all day (9a's hand clip)</summary>
            new GhostMove(GhostAction.Cruise, "Lazy Stretch", 2.5f, (t, s) =>
            {
                float k = Hold(t, .2f, .35f);
                return P(pitch: -14f * k, headPitch: -15f * k, tall: 1f + 0.08f * k);
            }, false, GhostExtra.None, "GE_9a_BigStretchUp"),

            /// <summary>31a: squashes into the seat as it lands and springs back up, the hat hopping</summary>
            new GhostMove(GhostAction.Landing, "Squash", 0.7f, (t, s) =>
            {
                float hit = Bump(t, 0f, .35f);
                float spring = Bump(t, .3f, .75f);
                return P(tall: 1f - 0.35f * hit + 0.1f * spring, wide: 1f + 0.25f * hit - 0.05f * spring,
                    lift: -0.3f * hit + 0.2f * spring, hatLift: 0.45f * Bump(t, .1f, .6f), tailUp: 40f * hit);
            }),

            /// <summary>31b: lands, bounces once more, and wobbles to a stop</summary>
            new GhostMove(GhostAction.Landing, "Bounce", 0.9f, (t, s) =>
            {
                float hit = Bump(t, 0f, .25f);
                float hop = Bump(t, .22f, .6f);
                float wobble = Ring(Span(t, .55f, 1f), 0.4f, 3f, 3f);
                return P(tall: 1f - 0.2f * hit + 0.06f * hop, wide: 1f + 0.15f * hit, lift: -0.15f * hit + 0.35f * hop,
                    roll: s * 8f * wobble, hatLift: 0.25f * Bump(t, .25f, .7f));
            }),

            /// <summary>32a: flinches away from the rival that just shaved past, squashing, the hat jumping</summary>
            new GhostMove(GhostAction.NearMiss, "Flinch", 0.9f, (t, s) =>
            {
                float k = Hold(Span(t, 0f, .95f), .15f, .5f);
                return P(roll: -s * 26f * k, shift: -s * 0.3f * k, yaw: -s * 12f * k, tall: 1f - 0.12f * k, headYaw: s * 30f * k,
                    hatLift: 0.45f * Bump(t, .05f, .5f), tailUp: 40f * k);
            }),

            /// <summary>32b: whoa! jumps up in its seat and looks round at the rival as it goes by</summary>
            new GhostMove(GhostAction.NearMiss, "Whoa", 1.0f, (t, s) =>
            {
                float pop = Bump(t, 0f, .45f);
                float look = Hold(t, .15f, .35f);
                return P(lift: 0.5f * pop, tall: 1f + 0.12f * pop, wide: 1f - 0.05f * pop, headYaw: s * 60f * look,
                    yaw: s * 25f * look, hatLift: 0.6f * Bump(t, .05f, .6f), tailUp: 45f * pop);
            }),

            /// <summary>33a: looks back down at the parcel on its rack, then a little nod: still there</summary>
            new GhostMove(GhostAction.ParcelCheck, "Peek Back", 1.4f, (t, s) =>
            {
                float k = Hold(t, .2f, .3f);
                float nod = Bump(t, .55f, .75f);
                return P(yaw: s * 55f * k, headYaw: s * 55f * k, headPitch: 25f * k + 12f * nod, roll: s * 6f * k);
            }),

            /// <summary>33b: a glance at the parcel, eyes front, a sharp double take back at it, and a relieved sag</summary>
            new GhostMove(GhostAction.ParcelCheck, "Double Check", 1.6f, (t, s) =>
            {
                float glance = Arc(Span(t, 0f, .3f));
                float take = Hold(Span(t, .4f, .85f), .2f, .3f);
                float sag = Bump(t, .8f, 1f);
                return P(yaw: s * (25f * glance + 60f * take), headYaw: s * (45f * glance + 55f * take),
                    headPitch: 20f * (glance + take), lift: 0.15f * Bump(t, .4f, .55f), tall: 1f - 0.07f * sag);
            })
        };
    }
}
