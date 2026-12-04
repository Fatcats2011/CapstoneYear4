/// <summary>
/// Every emote the ghost can play. Each one has several versions (see GhostMoves). New ones go on the end: arrays are
/// indexed by it. WallBump is a short reaction (the scooter hit a wall), not a full emote. The ones after it are the
/// driving moves, which come by themselves while the ghost just drives (DrivingEmoteRules): Landing and NearMiss are short
/// reactions too, the rest short ambient moves (TurnLean, LookBack, SideGlance, Cruise, ParcelCheck)
/// </summary>
public enum GhostAction
{
    Cackle, FistShake, DeliveryFlourish, HoldYourHat, Wheee, SeeingStars, TreasureHold, JumpScare, Bored,
    Taunt, BigWave, HatShowOff, Materialise, WarmUp, RevBounce, Victory, Tantrum, FadeAway,
    Scheme, SideEye, Impatient, Raspberry, MirrorCheck, KnuckleCrack, CrownPolish,
    WallBump,
    TurnLean, LookBack, SideGlance, Cruise, Landing, NearMiss, ParcelCheck
}
