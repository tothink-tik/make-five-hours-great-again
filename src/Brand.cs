using System.Reflection;

[assembly: AssemblyProduct(AutoPilot.Brand.Name)]
[assembly: AssemblyCopyright("Copyright © 2026 tothink-tik and contributors · GPL-3.0-only")]
[assembly: AssemblyVersion(AutoPilot.Brand.Version + ".0")]
[assembly: AssemblyFileVersion(AutoPilot.Brand.Version + ".0")]

namespace AutoPilot {
    internal static class Brand {
        internal const string Name = "让五小时再次伟大";
        internal const string Version = "1.4.1";
        internal const string Panel = Name + ".exe";
        // Keep the existing install and data IDs so this is an upgrade for existing users.
        internal const string DataFolder = "CodexAutoPilot";
    }
}
