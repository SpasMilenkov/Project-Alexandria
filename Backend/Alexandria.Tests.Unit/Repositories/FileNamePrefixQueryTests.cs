using Alexandria.Data.Context;
using Alexandria.Repositories;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Tests.Unit.Repositories;

public class FileNamePrefixQueryTests
{
    private const string Injection = "x'; DROP TABLE \"Files\"; --";

    private static string Sql(string prefix)
    {
        var options = new DbContextOptionsBuilder<AlexandriaDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only;Username=postgres;Password=postgres")
            .Options;

        using var context = new AlexandriaDbContext(options);

        return FileRepository.BuildNamesStartingWithQuery(context, Guid.NewGuid(), Guid.NewGuid(), prefix)
            .ToQueryString();
    }

    // ToQueryString lists parameter values as "--" comment lines above the statement itself.
    private static string StatementOnly(string sql) => string.Join('\n', sql
        .Split('\n')
        .Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal)));

    [Fact]
    public void Prefix_query_ignores_case_and_escapes_wildcards()
    {
        var sql = Sql("IMG_0001");

        sql.Should().Contain("='img\\_0001%'");
        StatementOnly(sql).Should().MatchRegex("lower\\(f\\.\"Name\"\\) LIKE @\\w+");
    }

    [Fact]
    public void Prefix_query_sends_the_prefix_as_a_parameter_never_as_sql()
    {
        var statement = StatementOnly(Sql(Injection));

        statement.Should().MatchRegex("LIKE @\\w+");
        statement.Should().NotContain("drop table", "the prefix is lowered before it is sent");
        statement.Should().NotContain("DROP TABLE");
    }
}
