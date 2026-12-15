namespace Pacer
{
    internal static class Checks
    {
        static void Main()
        {
            BudgetTests.Run();
            WeeklyPaceTests.Run();
            AwakeWindowTests.Run();
            ForecastTests.Run();
            ReaderTests.Run();
            System.Console.WriteLine("Shared budget and reader checks passed.");
        }
    }
}
