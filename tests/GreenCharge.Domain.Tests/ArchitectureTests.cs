using System.Reflection;

using GreenCharge.Domain.Energy;

using Shouldly;

namespace GreenCharge.Domain.Tests;

public class ArchitectureTests
{
    [Theory]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Npgsql")]
    [InlineData("GreenCharge.Infrastructure")]
    [InlineData("GreenCharge.Api")]
    public void Domain_does_not_depend_on_infrastructure(string forbiddenPrefix)
    {
        Assembly domain = typeof(HalfHourInterval).Assembly;

        domain.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ShouldNotContain(name => name.StartsWith(forbiddenPrefix, StringComparison.Ordinal));
    }
}
