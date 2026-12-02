using Reparo.Web.Domain;

namespace Reparo.Tests.Domain;

public class TrackingAccessTests
{
    private static readonly DateTime T0 = ServiceOrderTests.T0;

    [Fact]
    public void Pin_is_six_readable_characters_and_only_its_hash_is_kept()
    {
        var o = ServiceOrderTests.NewOrder();
        var pin = o.IssueTrackingPin();

        Assert.Matches("^[2-9A-HJ-NP-Z]{6}$", pin);
        Assert.DoesNotContain(pin, System.Text.Encoding.UTF8.GetString(o.Tracking!.PinHash));
        Assert.True(o.Tracking.Verify(pin, T0));
        Assert.True(o.Tracking.Verify($" {pin.ToLowerInvariant()} ", T0)); // forgiving about case and spaces
    }

    [Fact]
    public void Five_wrong_pins_lock_the_lookup_for_a_day_even_for_the_right_pin()
    {
        var o = ServiceOrderTests.NewOrder();
        var pin = o.IssueTrackingPin();
        var access = o.Tracking!;

        for (var i = 0; i < TrackingAccess.MaxFailures; i++) Assert.False(access.Verify("AAAAAA", T0));

        Assert.True(access.IsLocked(T0));
        Assert.False(access.Verify(pin, T0.AddHours(23)));
        Assert.True(access.Verify(pin, T0.AddDays(1).AddMinutes(1)));
    }

    [Fact]
    public void A_right_pin_resets_the_failure_count()
    {
        var o = ServiceOrderTests.NewOrder();
        var pin = o.IssueTrackingPin();
        var access = o.Tracking!;

        for (var i = 0; i < TrackingAccess.MaxFailures - 1; i++) access.Verify("AAAAAA", T0);
        Assert.True(access.Verify(pin, T0));
        for (var i = 0; i < TrackingAccess.MaxFailures - 1; i++) access.Verify("AAAAAA", T0);

        Assert.False(access.IsLocked(T0));
    }

    [Fact]
    public void Reissuing_replaces_the_old_pin_and_clears_the_lock()
    {
        var o = ServiceOrderTests.NewOrder();
        var oldPin = o.IssueTrackingPin();
        for (var i = 0; i < TrackingAccess.MaxFailures; i++) o.Tracking!.Verify("AAAAAA", T0);

        var newPin = o.IssueTrackingPin();

        Assert.False(o.Tracking!.IsLocked(T0));
        Assert.True(o.Tracking.Verify(newPin, T0));
        if (newPin != oldPin) Assert.False(o.Tracking.Verify(oldPin, T0));
    }
}
