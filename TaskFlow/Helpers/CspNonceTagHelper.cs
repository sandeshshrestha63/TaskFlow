using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace TaskFlow.Helpers
{
    // Adds this request's Content-Security-Policy nonce to every inline <script>, so the policy can forbid
    // all other inline script (an injected <script> has no valid nonce and does not run).
    [HtmlTargetElement("script")]
    public class CspNonceTagHelper : TagHelper
    {
        public const string ItemKey = "csp-nonce";

        [ViewContext, HtmlAttributeNotBound]
        public ViewContext ViewContext { get; set; } = null!;

        public override void Process(TagHelperContext context, TagHelperOutput output)
        {
            if (!output.Attributes.ContainsName("src") && ViewContext.HttpContext.Items[ItemKey] is string nonce)
                output.Attributes.SetAttribute("nonce", nonce);
        }
    }
}
