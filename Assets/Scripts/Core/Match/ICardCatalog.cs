#nullable enable
using System.Diagnostics.CodeAnalysis;
using MyCard.Core.Cards;

namespace MyCard.Core.Match
{
    /// <summary>
    /// 一局游戏中的CardId -> CardDefinition，包括从文件解析的卡牌和引擎直接生成卡牌(Coin)
    /// </summary>
    public interface ICardCatalog
    {
        bool TryGet(string cardId, [MaybeNullWhen(false)] out CardDefinition definition);
    }
}
