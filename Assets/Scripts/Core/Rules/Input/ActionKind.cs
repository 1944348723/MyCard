#nullable enable

namespace MyCard.Core.Rules
{
    /// <summary>
    /// 玩家行为类型
    /// </summary>
    public enum ActionKind
    {
        PlayCard,
        MinionAttack,
        UseHeroPower,
        EndTurn,
        Concede,
        SubmitMulligan
    }
}
