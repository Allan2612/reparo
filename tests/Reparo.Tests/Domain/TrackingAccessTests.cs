using Reparo.Web.Domain;

namespace Reparo.Tests.Domain;

/// <summary>The PIN itself. Counting attempts and locking live in the database: see Infrastructure/TrackingGateTests.</summary>
public class TrackingAccessTests
{
    [Fact]
    public void Pin_is_six_readable_characters_and_only_its_hash_is_kept()
    {
        var o = ServiceOrderTests.NewOrder();
        var pin = o.IssueTrackingPin();

        Assert.Matches("^[2-9A-HJ-NP-Z]{6}$", pin);
        Assert.Equal(32, o.Tracking!.PinHash.Length);
        Assert.True(o.Tracking.Matches(pin));
        Assert.True(o.Tracking.Matches($" {pin.ToLowerInvariant()} ")); // forgiving about case and spaces
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AAAAAA")]
    [InlineData("AAAAAAA")]
    public void Wrong_or_empty_pins_do_not_match(string? attempt)
    {
        var o = ServiceOrderTests.NewOrder();
        var pin = o.IssueTrackingPin();
        if (attempt == pin) return; // 1 in 887 million

        Assert.False(o.Tracking!.Matches(attempt));
    }

    [Fact]
    public void Reissuing_replaces_the_old_pin_and_clears_the_lock_counters()
    {
        var o = ServiceOrderTests.NewOrder();
        var oldPin = o.IssueTrackingPin();

        var newPin = o.IssueTrackingPin();

        Assert.True(o.Tracking!.Matches(newPin));
        if (newPin != oldPin) Assert.False(o.Tracking.Matches(oldPin));
        Assert.Equal((0, (DateTime?)null), (o.Tracking.FailedAttempts, o.Tracking.LockedUntilUtc));
    }
}
