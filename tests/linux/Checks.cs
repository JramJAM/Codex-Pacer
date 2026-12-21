// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

namespace Pacer
{
    internal static class Checks
    {
        static void Main(string[] args)
        {
            var engine = System.Reflection.Assembly.ReflectionOnlyLoadFrom(args[0]);
            bool licensed = false;
            foreach (var attribute in engine.GetCustomAttributesData())
                if (attribute.AttributeType == typeof(System.Reflection.AssemblyMetadataAttribute) &&
                    (string)attribute.ConstructorArguments[0].Value == "License" &&
                    (string)attribute.ConstructorArguments[1].Value == "MIT + Commons Clause")
                    licensed = true;
            if (!licensed) throw new System.Exception("Missing Linux license metadata.");
            foreach (var name in engine.GetManifestResourceNames())
                if (name.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase))
                    throw new System.Exception("Unexpected bundled JSON in the Linux engine.");
            ThemeCatalogTests.Run();
            BudgetTests.Run();
            WeeklyPaceTests.Run();
            ForecastTests.Run();
            ReaderTests.Run();
            System.Console.WriteLine("Shared budget and reader checks passed.");
        }
    }
}
