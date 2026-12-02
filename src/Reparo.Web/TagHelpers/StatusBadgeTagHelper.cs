using Microsoft.AspNetCore.Razor.TagHelpers;
using Reparo.Web.Domain;

namespace Reparo.Web.TagHelpers;

/// <summary>&lt;status-badge status="@order.Status" /&gt; renders the status as a colored badge.</summary>
[HtmlTargetElement("status-badge", TagStructure = TagStructure.WithoutEndTag)]
public sealed class StatusBadgeTagHelper : TagHelper
{
    public OrderStatus Status { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var color = Status switch
        {
            OrderStatus.Received or OrderStatus.Diagnosing => "text-bg-secondary",
            OrderStatus.AwaitingApproval or OrderStatus.WaitingForParts => "text-bg-warning",
            OrderStatus.InRepair => "text-bg-primary",
            OrderStatus.Ready => "text-bg-success",
            OrderStatus.Delivered => "text-bg-light border",
            _ => "text-bg-dark",
        };
        output.TagName = "span";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", $"badge {color}");
        output.Content.SetContent(Labels.Of(Status));
    }
}
