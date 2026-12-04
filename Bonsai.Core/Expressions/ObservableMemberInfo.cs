using System;

namespace Bonsai.Expressions
{
    /// <summary>
    /// Represents an observable member and the type of the values in its sequence.
    /// </summary>
    /// <param name="Name">The name of the member.</param>
    /// <param name="ElementType">The type of the values in the sequence.</param>
    public record struct ObservableMemberInfo(string Name, Type ElementType);
}
