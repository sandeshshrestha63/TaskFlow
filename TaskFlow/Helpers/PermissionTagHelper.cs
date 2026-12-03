using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using TaskFlow.Constants;

namespace TaskFlow.Helpers
{
    // <a tf-permission="@Permissions.TasksManage" ...> renders only if the user has that permission.
    // Hiding is for convenience; the controllers still enforce the same permission.
    [HtmlTargetElement(Attributes = "tf-permission")]
    public class PermissionTagHelper : TagHelper
    {
        [ViewContext, HtmlAttributeNotBound]
        public ViewContext ViewContext { get; set; } = null!;

        [HtmlAttributeName("tf-permission")]
        public string Permission { get; set; } = string.Empty;

        public override void Process(TagHelperContext context, TagHelperOutput output)
        {
            if (!Permissions.Has(ViewContext.HttpContext.User, Permission))
                output.SuppressOutput();
        }
    }
}
