using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Localization;

namespace UbbEvents.Web.Components.Inputs;

public sealed class WholeNumber<TValue> : InputNumber<TValue>
{
    [Inject]
    private IStringLocalizer<SharedResource> Texts { get; set; } = default!;

    protected override bool TryParseValueFromString(
        string? value, [MaybeNullWhen(false)] out TValue result, [NotNullWhen(false)] out string? validationErrorMessage)
    {
        if (base.TryParseValueFromString(value, out result, out validationErrorMessage))
        {
            return true;
        }

        validationErrorMessage = Texts["Form.WholeNumber"];
        return false;
    }
}
