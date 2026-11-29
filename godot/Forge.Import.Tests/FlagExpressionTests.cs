using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class FlagExpressionTests
{
    /// <summary>Flags 1 (set) and 2 (clear), int 3 holding 5, and enum 4 at the second of values 10, 11, and 12.</summary>
    sealed class Values : IFlagValues
    {
        public Dictionary<uint, long[][]> Expressions { get; } = new();
        public bool? Bool(uint flag) => flag switch { 1 => true, 2 => false, _ => null };
        public int? Int(uint flag) => flag == 3 ? 5 : null;
        public (uint Value, IReadOnlyList<uint> Order)? Enum(uint flag) =>
            flag == 4 ? (11u, new uint[] { 10, 11, 12 }) : null;
        public IReadOnlyList<long[]>? Expression(uint name) => Expressions.GetValueOrDefault(name);
    }

    static bool? Evaluate(params long[][] tokens)
    {
        var values = new Values();
        values.Expressions[100] = tokens;
        return FlagExpression.Evaluate(100, values);
    }

    [Fact]
    public void CombinesFlags()
    {
        Assert.True(Evaluate([0, 1]));
        Assert.False(Evaluate([0, 1], [0, 2], [3]));
        Assert.True(Evaluate([0, 1], [0, 2], [4]));
        Assert.True(Evaluate([0, 1], [0, 2], [5], [3]));
    }

    [Theory]
    [InlineData(1, 11, true)]
    [InlineData(1, 10, false)]
    // After a value, not at it.
    [InlineData(12, 10, true)]
    [InlineData(12, 11, false)]
    [InlineData(12, 12, false)]
    public void ComparesAnEnumByItsPlaceInItsValues(long op, long value, bool expected) =>
        Assert.Equal(expected, Evaluate([op, 4], [2, value]));

    [Theory]
    [InlineData(15, 5, true)]
    [InlineData(15, 4, false)]
    [InlineData(18, 6, true)]
    [InlineData(18, 5, false)]
    [InlineData(19, 4, true)]
    [InlineData(19, 5, false)]
    public void ComparesAnInt(long op, long value, bool expected) =>
        Assert.Equal(expected, Evaluate([op, 3], [16, value]));

    [Fact]
    public void UsesAnotherExpression()
    {
        var values = new Values();
        values.Expressions[100] = [[10, 101], [5]];
        values.Expressions[101] = [[0, 2]];
        Assert.True(FlagExpression.Evaluate(100, values));
    }

    [Fact]
    public void GivesNoAnswerRatherThanGuessing()
    {
        Assert.Null(Evaluate([0, 9]));                 // a missing flag
        Assert.Null(Evaluate([8, 4, 11]));             // an operator not worked out
        Assert.Null(Evaluate([12, 4], [16, 10]));      // the wrong kind of constant
        Assert.Null(Evaluate([12, 4], [2, 99]));       // a value the enum does not have
        Assert.Null(Evaluate([0, 1], [3]));            // too little to combine
        Assert.Null(Evaluate([0, 1], [0, 2]));         // two results
        Assert.Null(Evaluate([10, 100]));              // uses itself
        Assert.Null(FlagExpression.Evaluate(7, new Values()));
    }
}
