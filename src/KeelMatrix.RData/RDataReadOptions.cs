namespace KeelMatrix.RData;

/// <summary>Immutable per-read ceilings. Pass zero to admit no units of a resource.</summary>
public sealed class RDataReadOptions
{
    /// <summary>Creates limits at or below the package defaults.</summary>
    public RDataReadOptions(int maxInputBytes = 268435456, int maxDecodedBytes = 536870912,
        int maxVectorElements = 16777216, int maxNodes = 1000000, int maxDepth = 64,
        int maxStringBytes = 1048576, int maxTotalStringBytes = 67108864, int maxAttributes = 32)
    {
        MaxInputBytes = Limit(maxInputBytes, 268435456, nameof(maxInputBytes));
        MaxDecodedBytes = Limit(maxDecodedBytes, 536870912, nameof(maxDecodedBytes));
        MaxVectorElements = Limit(maxVectorElements, 16777216, nameof(maxVectorElements));
        MaxNodes = Limit(maxNodes, 1000000, nameof(maxNodes));
        MaxDepth = Limit(maxDepth, 64, nameof(maxDepth));
        MaxStringBytes = Limit(maxStringBytes, 1048576, nameof(maxStringBytes));
        MaxTotalStringBytes = Limit(maxTotalStringBytes, 67108864, nameof(maxTotalStringBytes));
        MaxAttributes = Limit(maxAttributes, 32, nameof(maxAttributes));
    }

    private static int Limit(int value, int ceiling, string name) =>
        value >= 0 && value <= ceiling ? value : throw new ArgumentOutOfRangeException(name);
    /// <summary>Maximum bytes consumed from the caller.</summary>
    public int MaxInputBytes { get; }
    /// <summary>Maximum uncompressed bytes.</summary>
    public int MaxDecodedBytes { get; }
    /// <summary>Maximum combined elements in vectors, including metadata and expansions.</summary>
    public int MaxVectorElements { get; }
    /// <summary>Maximum serialized nodes, including references and attributes.</summary>
    public int MaxNodes { get; }
    /// <summary>Maximum nested value depth. The root is at depth one.</summary>
    public int MaxDepth { get; }
    /// <summary>Maximum encoded length of one string.</summary>
    public int MaxStringBytes { get; }
    /// <summary>Maximum total encoded string bytes.</summary>
    public int MaxTotalStringBytes { get; }
    /// <summary>Maximum semantic attributes on one object.</summary>
    public int MaxAttributes { get; }
}
