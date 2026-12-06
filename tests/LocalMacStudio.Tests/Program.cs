using System.Reflection;

namespace LocalMacStudio.Tests;

internal static class Program
{
    private static async Task<int> Main()
    {
        Type[] testClasses =
        [
            typeof(MacValidationAndGeneratorTests),
            typeof(AdapterDiscoveryAndCapabilityTests),
            typeof(OrchestratorTests),
            typeof(InfrastructureAndSqliteTests)
        ];

        int passed = 0;
        int failed = 0;

        foreach (Type testClass in testClasses)
        {
            object instance = Activator.CreateInstance(testClass)!;
            IEnumerable<MethodInfo> methods = testClass
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.GetCustomAttribute<TestFactAttribute>() is not null);

            foreach (MethodInfo method in methods)
            {
                string fullName = $"{testClass.Name}.{method.Name}";
                try
                {
                    object? result = method.Invoke(instance, null);
                    if (result is Task task)
                    {
                        await task;
                    }
                    passed++;
                    Console.WriteLine($"[PASS] {fullName}");
                }
                catch (TargetInvocationException tie) when (tie.InnerException is not null)
                {
                    failed++;
                    Console.WriteLine($"[FAIL] {fullName}: {tie.InnerException.Message}");
                }
                catch (Exception ex)
                {
                    failed++;
                    Console.WriteLine($"[FAIL] {fullName}: {ex.Message}");
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Test Summary: {passed} passed, {failed} failed, {passed + failed} total.");
        return failed == 0 ? 0 : 1;
    }
}
