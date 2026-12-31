// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace FlowOS.Tests.Integration.Web;

// A host built straight on WebApplicationFactory keeps the key path of appsettings, which a runner cannot open, and logs
// «error reading the key ring» (#13928). The environment variable stands below UseSetting, so a test that names its own
// path keeps it; FlowOSWebFactory replaces the store altogether.
internal static class TestDataProtectionKeys
{
    private const string Variable = "DataProtection__KeyPath";

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries", Justification = "A test assembly: the variable is set before the first host is built.")]
    internal static void PointAtTemporaryDirectory()
    {
        if (Environment.GetEnvironmentVariable(Variable) is null)
            Environment.SetEnvironmentVariable(Variable, Path.Combine(Path.GetTempPath(), "flowos-web-tests", Guid.NewGuid().ToString("N"), "dp-keys"));
    }
}
