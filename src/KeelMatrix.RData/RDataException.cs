namespace KeelMatrix.RData;

/// <summary>Stable categories for data-file failures.</summary>
public enum RDataError
{
    /// <summary>Inconsistent or truncated data, including failed gzip integrity.</summary>
    InvalidFormat,
    /// <summary>Unrecognized serialization or compression format.</summary>
    UnsupportedFormat,
    /// <summary>Unsupported value or ALTREP constructor.</summary>
    UnsupportedType,
    /// <summary>Unrecognized class or semantic attribute.</summary>
    UnsupportedClass,
    /// <summary>Unsupported declared character encoding.</summary>
    UnsupportedEncoding,
    /// <summary>Invalid or unsupported object reference.</summary>
    InvalidReference,
    /// <summary>A per-operation resource ceiling was exceeded.</summary>
    LimitExceeded,
    /// <summary>More data follows the single decoded root.</summary>
    TrailingDecodedData,
}

/// <summary>Describes a data-file failure without including file-supplied text.</summary>
public sealed class RDataException : Exception
{
    internal RDataException(RDataError error, long? offset = null, int? type = null)
        : base(error == RDataError.UnsupportedClass
            ? "Unsupported R class or attribute. Export an admitted base profile at the producer."
            : "R data read failed (" + error + ").")
    {
        Error = error;
        DecodedOffset = offset;
        TypeIdentifier = type;
    }

    /// <summary>Gets the stable error category.</summary>
    public RDataError Error { get; }
    /// <summary>Gets the decoded byte offset when available.</summary>
    public long? DecodedOffset { get; }
    /// <summary>Gets the serialized type identifier when available.</summary>
    public int? TypeIdentifier { get; }
}
