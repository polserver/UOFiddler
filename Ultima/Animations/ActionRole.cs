/***************************************************************************
 *
 * $Author: Turley
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/


namespace Ultima.Animations
{
    /// <summary>
    /// What an action shows, independent of the body type's action layout.
    /// </summary>
    public enum ActionRole
    {
        None,
        Walk,
        Run,
        Idle,
        Fidget,
        Alert,
        Eat,
        LieDown,
        CombatIdle,
        CombatAdvance,
        Attack1,
        Attack2,
        Attack3,
        AttackBow,
        AttackCrossbow,
        AttackThrow,
        Punch,
        Pillage,
        Stomp,
        Cast1,
        Cast2,
        Block,
        GetHit,
        GetHitInAir,
        Die1,
        Die2,
        Fly,
        TakeOff,
        MountWalk,
        MountRun,
        MountIdle,
        MountAttack,
        Emote
    }
}
