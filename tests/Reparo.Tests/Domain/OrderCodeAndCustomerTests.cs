using Reparo.Web.Domain;

namespace Reparo.Tests.Domain;

public class OrderCodeAndCustomerTests
{
    [Theory]
    [InlineData(1, "R-00001")]
    [InlineData(142, "R-00142")]
    [InlineData(123456, "R-123456")]
    public void Code_is_R_plus_five_digits(int id, string code) => Assert.Equal(code, OrderCode.Format(id));

    [Theory]
    [InlineData("R-00142", 142)]
    [InlineData(" r00142 ", 142)]
    [InlineData("R 142", 142)]
    [InlineData("142", 142)]
    public void Code_parsing_is_forgiving_about_format(string input, int id)
    {
        Assert.True(OrderCode.TryParse(input, out var parsed));
        Assert.Equal(id, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("R-")]
    [InlineData("R-0")]
    [InlineData("R-12a")]
    [InlineData("R-5-")]
    [InlineData("1234567890")]
    [InlineData("٣٤")] // non-ASCII digits
    public void Bad_codes_do_not_parse(string? input) => Assert.False(OrderCode.TryParse(input, out _));

    [Fact]
    public void Phone_is_stored_as_digits_and_matched_on_the_last_four()
    {
        var c = new Customer("Ana", "+506 8888-1234");

        Assert.Equal("50688881234", c.Phone);
        Assert.True(c.PhoneEndsWith("1234"));
        Assert.False(c.PhoneEndsWith("4321"));
        Assert.False(c.PhoneEndsWith("234"));
        Assert.False(c.PhoneEndsWith(null));
    }

    [Theory]
    [InlineData("", "88881234")]
    [InlineData("Ana", "8888")]
    public void Customer_needs_a_name_and_a_full_phone(string name, string phone) =>
        Assert.Throws<DomainException>(() => new Customer(name, phone));
}
