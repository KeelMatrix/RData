using System.Runtime.CompilerServices;
using Xunit;

namespace KeelMatrix.RData.Tests;

public class TestEnvironment
{
    [ModuleInitializer]
    internal static void DisableMeasurement() => Environment.SetEnvironmentVariable("KEELMATRIX_NO_TELEMETRY", "1");

    [Fact]
    public void MeasurementIsDisabledInTheTestHost() =>
        Assert.Equal("1", Environment.GetEnvironmentVariable("KEELMATRIX_NO_TELEMETRY"));
}
