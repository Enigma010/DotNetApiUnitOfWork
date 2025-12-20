using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DotNetApiUnitOfWork;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DotNetApiUnitOfWork.UnitTests
{
    public class UnitOfWorksTests
    {
        private class FakeUnitOfWork : IUnitOfWork
        {
            public List<string> Calls { get; } = new List<string>();
            public bool ThrowOnCommit { get; set; }
            public bool ThrowOnRollback { get; set; }

            public Task Begin()
            {
                Calls.Add("Begin");
                return Task.CompletedTask;
            }

            public Task Commit()
            {
                Calls.Add("Commit");
                if (ThrowOnCommit)
                {
                    throw new InvalidOperationException("Commit failed");
                }
                return Task.CompletedTask;
            }

            public Task Rollback()
            {
                Calls.Add("Rollback");
                if (ThrowOnRollback)
                {
                    throw new InvalidOperationException("Rollback failed");
                }
                return Task.CompletedTask;
            }
        }

        [Fact]
        public async Task RunAsync_Commits_when_action_succeeds()
        {
            var f1 = new FakeUnitOfWork();
            var f2 = new FakeUnitOfWork();

            await using var unitOfWorks = new UnitOfWorks(new[] { f1, f2 }, NullLogger.Instance);

            await unitOfWorks.RunAsync(async () => { await Task.CompletedTask; });

            Assert.Contains("Begin", f1.Calls);
            Assert.Contains("Commit", f1.Calls);
            Assert.DoesNotContain("Rollback", f1.Calls);

            Assert.Contains("Begin", f2.Calls);
            Assert.Contains("Commit", f2.Calls);
            Assert.DoesNotContain("Rollback", f2.Calls);
        }

        [Fact]
        public async Task RunAsync_RollsBack_when_action_throws()
        {
            var f1 = new FakeUnitOfWork();
            var f2 = new FakeUnitOfWork();

            await using var unitOfWorks = new UnitOfWorks(new[] { f1, f2 }, NullLogger.Instance);

            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await unitOfWorks.RunAsync(async () => throw new InvalidOperationException("boom")));

            Assert.Contains("Begin", f1.Calls);
            Assert.Contains("Rollback", f1.Calls);
            Assert.DoesNotContain("Commit", f1.Calls);

            Assert.Contains("Begin", f2.Calls);
            Assert.Contains("Rollback", f2.Calls);
            Assert.DoesNotContain("Commit", f2.Calls);
        }

        [Fact]
        public async Task RunAsync_ThrowsAggregate_when_rollback_fails()
        {
            var f1 = new FakeUnitOfWork { ThrowOnRollback = true };
            var f2 = new FakeUnitOfWork();

            await using var unitOfWorks = new UnitOfWorks(new[] { f1, f2 }, NullLogger.Instance);

            await Assert.ThrowsAsync<AggregateException>(async () =>
                await unitOfWorks.RunAsync(async () => throw new InvalidOperationException("boom")));

            // Rollback was attempted on each unit (records before throwing)
            Assert.Contains("Rollback", f1.Calls);
            Assert.Contains("Rollback", f2.Calls);
        }

        [Fact]
        public void Dispose_DoesNotThrow_and_attempts_rollback_when_not_completed()
        {
            var f = new FakeUnitOfWork { ThrowOnRollback = true };
            var unitOfWorks = new UnitOfWorks(new[] { f }, NullLogger.Instance);

            // Dispose must not throw even if rollback fails (suppressed in DisposeAsync)
            var ex = Record.Exception(() => unitOfWorks.Dispose());
            Assert.Null(ex);

            // Rollback should have been attempted (Fake records call before throwing)
            Assert.Contains("Rollback", f.Calls);
        }
    }
}