namespace Pacer
{
    internal static class Checks
    {
        static void Main(string[] args)
        {
            var engine = System.Reflection.Assembly.ReflectionOnlyLoadFrom(args[0]);
            using (var stream = engine.GetManifestResourceStream("modern-color-schemes.json"))
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                string digest = System.BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                if (digest != System.IO.File.ReadAllText("tests/catalog.sha256").Trim())
                    throw new System.Exception("The final Linux engine contains an unapproved theme catalog.");
            }
            BudgetTests.Run();
            WeeklyPaceTests.Run();
            AwakeWindowTests.Run();
            ForecastTests.Run();
            ReaderTests.Run();
            System.Console.WriteLine("Shared budget and reader checks passed.");
        }
    }
}
