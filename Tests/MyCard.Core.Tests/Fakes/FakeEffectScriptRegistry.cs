using System;
using System.Collections.Generic;
using MyCard.Core.Effects;

namespace MyCard.Core.Tests.Fakes
{
    /// <summary>
    /// An <see cref="IEffectScriptRegistry"/> backed by an explicit set of references.
    /// </summary>
    /// <remarks>
    /// The real registry and its registration pipeline belong to a later task; the parser
    /// only needs the yes/no answer, so this exercises the real interface rather than
    /// stubbing the parser's behaviour. Tests state exactly which references a build knows,
    /// which is what makes the unregistered-reference case (Requirement 1.7) expressible.
    /// </remarks>
    public sealed class FakeEffectScriptRegistry : IEffectScriptRegistry
    {
        private readonly HashSet<string> _registered;

        public FakeEffectScriptRegistry(params string[] registered)
        {
            _registered = new HashSet<string>(StringComparer.Ordinal);
            if (registered != null)
            {
                for (int i = 0; i < registered.Length; i++)
                {
                    _registered.Add(registered[i]);
                }
            }
        }

        public bool IsRegistered(string effectScriptRef)
        {
            return effectScriptRef != null && _registered.Contains(effectScriptRef);
        }
    }
}