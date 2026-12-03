using Microsoft.AspNetCore.Razor.TagHelpers;
using Reparo.Web.Domain;

namespace Reparo.Web.TagHelpers;

/// <summary>&lt;status-badge status="@order.Status" /&gt; renders the status as a tinted badge.</summary>
[HtmlTargetElement("status-badge", TagStructure = TagStructure.WithoutEndTag)]
public sealed class StatusBadgeTagHelper : TagHelper
{
    public OrderStatus Status { get; set; }

    public static string Tone(OrderStatus status) => status switch
    {
        OrderStatus.AwaitingApproval or OrderStatus.WaitingForParts => "status-wait",
        OrderStatus.InRepair => "status-work",
        OrderStatus.Ready => "status-ready",
        OrderStatus.Delivered => "status-done",
        OrderStatus.Cancelled or OrderStatus.Abandoned => "status-stop",
        _ => "",
    };

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "span";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", $"status {Tone(Status)}".TrimEnd());
        output.Content.SetContent(Labels.Of(Status));
    }
}
