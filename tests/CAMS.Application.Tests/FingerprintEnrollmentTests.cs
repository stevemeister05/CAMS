using CAMS.Application.Common;
using CAMS.Application.Common.Clocking;
using CAMS.Application.Common.Exceptions;
using CAMS.Application.Common.Filtering;
using CAMS.Application.Common.Pagination;
using CAMS.Application.Fingerprint;
using CAMS.Application.Member;
using CAMS.Application.Member.DTOs;
using CAMS.Domain.Entities;
using Xunit;
using DomainMember = CAMS.Domain.Entities.Member;

namespace CAMS.Application.Tests;

public sealed class FingerprintEnrollmentTests
{
    [Fact]
    public async Task EmptyMemberIdIsRejectedBeforePersistence()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(() =>
            fixture.Service.EnrollFingerprintAsync(Guid.Empty, Request()));

        Assert.Equal(0, fixture.Repository.MemberLookups);
        fixture.AssertNothingSaved();
    }

    [Fact]
    public async Task NullRequestIsRejectedBeforePersistence()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(() =>
            fixture.Service.EnrollFingerprintAsync(fixture.Member.Id, null!));

        fixture.AssertNothingSaved();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(new byte[0])]
    public async Task MissingTemplateIsRejectedBeforeMemberLookup(byte[]? template)
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(() =>
            fixture.Service.EnrollFingerprintAsync(fixture.Member.Id,
                new EnrollFingerprintRequest { Template = template! }));

        Assert.Equal(0, fixture.Repository.MemberLookups);
        fixture.AssertNothingSaved();
    }

    [Fact]
    public async Task LabelExceedingDatabaseLimitIsRejectedBeforeMemberLookup()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ValidationException>(() =>
            fixture.Service.EnrollFingerprintAsync(fixture.Member.Id,
                Request(new string('a', 51))));

        Assert.Equal(0, fixture.Repository.MemberLookups);
        fixture.AssertNothingSaved();
    }

    [Fact]
    public async Task MissingMemberIsRejected()
    {
        var fixture = new Fixture();
        fixture.Repository.Member = null;

        await Assert.ThrowsAsync<NotFoundException>(() =>
            fixture.Service.EnrollFingerprintAsync(fixture.Member.Id, Request()));

        fixture.AssertNothingSaved();
    }

    [Fact]
    public async Task InactiveMemberIsRejected()
    {
        var fixture = new Fixture();
        fixture.Member.IsActive = false;

        await Assert.ThrowsAsync<ConflictException>(() =>
            fixture.Service.EnrollFingerprintAsync(fixture.Member.Id, Request()));

        fixture.AssertNothingSaved();
    }

    [Fact]
    public async Task DuplicateFingerIsRejectedWithoutReplacingExistingTemplate()
    {
        var fixture = new Fixture();
        var originalTemplate = new byte[] { 9, 8, 7 };
        fixture.Repository.ExistingFingerprint = new MemberFingerprint
        {
            MemberId = fixture.Member.Id,
            FingerLabel = "Right Thumb",
            ProtectedTemplate = originalTemplate
        };

        await Assert.ThrowsAsync<ConflictException>(() =>
            fixture.Service.EnrollFingerprintAsync(fixture.Member.Id,
                Request("  Right Thumb  ")));

        Assert.Equal("Right Thumb", fixture.Repository.LookupFingerLabel);
        Assert.Same(originalTemplate, fixture.Repository.ExistingFingerprint.ProtectedTemplate);
        fixture.AssertNothingSaved();
    }

    [Theory]
    [InlineData("  Right Thumb  ", "Right Thumb")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public async Task EnrollmentProtectsTemplateAndSavesNormalizedLabelWithUtcTimestamp(
        string? requestedLabel, string? expectedLabel)
    {
        var fixture = new Fixture();
        var request = Request(requestedLabel);

        var result = await fixture.Service.EnrollFingerprintAsync(fixture.Member.Id, request);

        var saved = Assert.IsType<MemberFingerprint>(fixture.Repository.AddedFingerprint);
        Assert.Equal(fixture.Member.Id, saved.MemberId);
        Assert.Equal(expectedLabel, saved.FingerLabel);
        Assert.Equal(expectedLabel, fixture.Repository.LookupFingerLabel);
        Assert.True(saved.IsActive);
        Assert.Equal(fixture.Clock.UtcNow, saved.CreatedAt);
        Assert.Same(request.Template, fixture.Protector.PlainTemplate);
        Assert.Same(fixture.Protector.ProtectedTemplate, saved.ProtectedTemplate);
        Assert.NotEqual(request.Template, saved.ProtectedTemplate);
        Assert.Equal(1, fixture.UnitOfWork.SaveCalls);
        Assert.Equal(saved.Id, result.Id);
        Assert.Equal(saved.MemberId, result.MemberId);
        Assert.Equal(expectedLabel, result.FingerLabel);
        Assert.True(result.IsActive);
    }

    private static EnrollFingerprintRequest Request(string? label = "Right Thumb") => new()
    {
        Template = [1, 2, 3],
        FingerLabel = label
    };

    private sealed class Fixture
    {
        public DomainMember Member { get; } = new() { IsActive = true };
        public FakeMemberRepository Repository { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public FakeClock Clock { get; } = new();
        public FakeProtector Protector { get; } = new();
        public MemberService Service { get; }

        public Fixture()
        {
            Repository.Member = Member;
            Service = new MemberService(Repository, UnitOfWork, Clock, Protector);
        }

        public void AssertNothingSaved()
        {
            Assert.Null(Repository.AddedFingerprint);
            Assert.Null(Protector.PlainTemplate);
            Assert.Equal(0, UnitOfWork.SaveCalls);
        }
    }

    private sealed class FakeClock : IApplicationClock
    {
        public DateTime UtcNow { get; } = new(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc);
        public DateTime LocalNow => UtcNow.AddHours(8);
    }

    private sealed class FakeProtector : IFingerprintTemplateProtector
    {
        public byte[]? PlainTemplate { get; private set; }
        public byte[] ProtectedTemplate { get; } = [4, 5, 6];

        public byte[] Protect(byte[] template)
        {
            PlainTemplate = template;
            return ProtectedTemplate;
        }

        public byte[] Unprotect(byte[] protectedTemplate) => throw new NotSupportedException();
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCalls { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            return Task.FromResult(1);
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeMemberRepository : IMemberRepository
    {
        public DomainMember? Member { get; set; }
        public MemberFingerprint? ExistingFingerprint { get; set; }
        public MemberFingerprint? AddedFingerprint { get; private set; }
        public string? LookupFingerLabel { get; private set; }
        public int MemberLookups { get; private set; }

        public Task<DomainMember?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            MemberLookups++;
            return Task.FromResult(Member?.Id == id ? Member : null);
        }

        public Task<MemberFingerprint?> GetActiveFingerprintByMemberAsync(Guid memberId,
            string? fingerLabel, CancellationToken cancellationToken = default)
        {
            LookupFingerLabel = fingerLabel;
            return Task.FromResult(ExistingFingerprint);
        }

        public Task AddFingerprintAsync(MemberFingerprint fingerprint,
            CancellationToken cancellationToken = default)
        {
            AddedFingerprint = fingerprint;
            return Task.CompletedTask;
        }

        public Task<DomainMember?> GetByMobileNumberAsync(string mobileNumber,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<MemberFingerprint>> GetActiveFingerprintsAsync(
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PagedResult<DomainMember>> SearchAsync<TFilter>(PagedRequest<TFilter> request,
            CancellationToken cancellationToken = default) where TFilter : class, IFilter<DomainMember>
            => throw new NotSupportedException();
        public Task AddAsync(DomainMember entity, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task AddRangeAsync(IEnumerable<DomainMember> entities,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Update(DomainMember entity) => throw new NotSupportedException();
        public void Delete(DomainMember entity) => throw new NotSupportedException();
        public void DeleteRange(IEnumerable<DomainMember> entities) => throw new NotSupportedException();
    }
}
