#nullable enable
namespace MyCard.Core.Cards
{
    /// <summary>
    /// Formats a <see cref="CardPool"/> back into card data file text.
    /// </summary>
    /// <remarks>
    /// The output is canonical: one text per pool, byte for byte, regardless of the order
    /// the definitions were built in. That is what lets the round trip through
    /// <see cref="ICardParser"/> be checked by comparing text to text (Requirements 1.8,
    /// 1.9), and what keeps a regenerated data file free of spurious diffs.
    /// </remarks>
    public interface ICardSerializer
    {
        /// <summary>
        /// Returns text that <see cref="ICardParser.Parse"/> accepts and that parses back
        /// into a pool equal to <paramref name="pool"/> field by field.
        /// </summary>
        /// <exception cref="System.ArgumentNullException"><paramref name="pool"/> is null.</exception>
        string Serialize(CardPool pool);
    }
}
