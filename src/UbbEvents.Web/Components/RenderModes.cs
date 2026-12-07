using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace UbbEvents.Web.Components;

public static class RenderModes
{
    public static readonly IComponentRenderMode Panel = new InteractiveServerRenderMode(prerender: false);
}