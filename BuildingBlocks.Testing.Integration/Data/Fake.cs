using Bogus;
using Bogus.Extensions.Poland;

namespace BuildingBlocks.Testing.Integration.Data;

/// <summary>
/// Random but valid data for tests that need many people or companies without colliding on a unique value. Every call
/// returns a new value, so a test that compares a value later keeps it in a variable.
/// </summary>
public static class Fake
{
    // Faker is not thread-safe and tests run in parallel, so each call has its own.
    private static Faker Polish => new("pl");

    public static string Pesel() => Polish.Person.Pesel();

    public static string Nip() => Polish.Company.Nip();
}
