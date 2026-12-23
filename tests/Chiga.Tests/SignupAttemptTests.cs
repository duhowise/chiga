using Chiga.Core;
using Xunit;

namespace Chiga.Tests;

public class SignupAttemptTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Touch_Keeps_The_First_Seen_Time_And_Counts_Code_Sends()
    {
        var first = SignupAttempts.Touch(null, "owner@adomops.gh", "Adom Nsuo", FixedNow);
        Assert.Equal("owner@adomops.gh", first.Email);
        Assert.Equal("Adom Nsuo", first.ShopName);
        Assert.Equal(1, first.CodeSends);
        Assert.Equal(FixedNow.ToUniversalTime().ToString("O"), first.FirstSeenAt);
        Assert.Equal(FixedNow.ToUniversalTime().ToString("O"), first.LastCodeAt);
        Assert.Equal("Waiting", SignupAttempts.StateLabel(first, FixedNow));

        var later = FixedNow.AddMinutes(20);
        var second = SignupAttempts.Touch(first, "owner@adomops.gh", "  ", later);
        Assert.Equal(2, second.CodeSends);
        Assert.Equal(first.FirstSeenAt, second.FirstSeenAt);
        Assert.Equal(later.ToUniversalTime().ToString("O"), second.LastCodeAt);
        Assert.Equal("Adom Nsuo", second.ShopName);
        Assert.Equal("Waiting", SignupAttempts.StateLabel(second, later));
        Assert.Equal("Expired", SignupAttempts.StateLabel(second, later.Add(AccessStore.CodeLifetime)));
    }

    [Fact]
    public void Follow_Up_Waits_A_Day_And_Allows_An_Unreadable_Timestamp()
    {
        var record = SignupAttempts.Touch(null, "owner@adomops.gh", "Adom Nsuo", FixedNow);
        Assert.True(SignupAttempts.CanFollowUp(record, FixedNow));

        record.LastFollowUpAt = FixedNow.ToUniversalTime().ToString("O");
        record.FollowUpCount = 1;
        Assert.False(SignupAttempts.CanFollowUp(record, FixedNow.AddHours(23)));
        Assert.False(SignupAttempts.CanFollowUp(record, FixedNow.AddHours(24).AddMinutes(-1)));
        Assert.True(SignupAttempts.CanFollowUp(record, FixedNow.AddHours(24)));
        Assert.True(SignupAttempts.CanFollowUp(record, FixedNow.AddHours(30)));

        record.LastFollowUpAt = "not-a-date";
        Assert.True(SignupAttempts.CanFollowUp(record, FixedNow));
    }
}
