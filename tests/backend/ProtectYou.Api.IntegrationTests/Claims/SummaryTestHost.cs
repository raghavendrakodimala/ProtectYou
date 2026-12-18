using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// The host of the claim-summary tests (T5.02, T5.02a): the Identity test host with a stand-in <see cref="IFlagFactsQuery"/>
/// (T5.01's <c>EfFlagFactsQuery</c> is not on this branch; the double returns the configured flags and holds no flag
/// logic) and a counter of every SQL command the context runs.
/// </summary>
internal sealed class SummaryTestHost
{
    private SummaryTestHost(IdentityWorkbenchFactory factory, StatementCounter counter)
    {
        Factory = factory;
        Counter = counter;
    }

    /// <summary>The host.</summary>
    public IdentityWorkbenchFactory Factory { get; }

    /// <summary>The SQL command counter.</summary>
    public StatementCounter Counter { get; }

    /// <summary>Creates the host.</summary>
    /// <param name="database">The collection's database.</param>
    /// <returns>The host.</returns>
    public static SummaryTestHost Create(TestDatabase database)
    {
        var counter = new StatementCounter();
        var factory = new IdentityWorkbenchFactory(database, services =>
        {
            services.ConfigureDbContext<WorkbenchDbContext>(options => options.AddInterceptors(counter));
        });
        return new SummaryTestHost(factory, counter);
    }

    /// <summary>Counts the SQL commands the context runs.</summary>
    internal sealed class StatementCounter : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> commands = new();

        /// <summary>The commands since the last reset.</summary>
        public IReadOnlyList<string> Commands => [.. commands];

        /// <summary>Forgets the commands counted so far.</summary>
        public void Reset() => commands.Clear();

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            commands.Enqueue(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            commands.Enqueue(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
