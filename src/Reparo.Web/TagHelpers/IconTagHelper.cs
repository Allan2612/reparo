using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Reparo.Web.TagHelpers;

/// <summary>&lt;icon name="wrench" /&gt; renders an icon from /icons.svg (Phosphor, MIT). Decorative: hidden from screen readers.</summary>
[HtmlTargetElement("icon", TagStructure = TagStructure.WithoutEndTag)]
public sealed class IconTagHelper : TagHelper
{
    public string Name { get; set; } = "";

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var extra = output.Attributes.TryGetAttribute("class", out var c) ? " " + c.Value : "";
        output.TagName = "svg";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "icon" + extra);
        output.Attributes.SetAttribute("aria-hidden", "true");
        output.Attributes.SetAttribute("focusable", "false");
        output.Content.SetHtmlContent($"<use href=\"/icons.svg#i-{System.Net.WebUtility.HtmlEncode(Name)}\"></use>");
    }
}
