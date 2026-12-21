namespace Pacer
{
    internal static class Checks
    {
        static void Main(string[] args)
        {
            var engine = System.Reflection.Assembly.ReflectionOnlyLoadFrom(args[0]);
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
