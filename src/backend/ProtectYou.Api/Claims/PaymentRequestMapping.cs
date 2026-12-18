using ProtectYou.Api.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Claims;

/// <summary>
/// Maps the E22 and E33 <see cref="PaymentRequest"/> to the Domain <see cref="PaymentInstruction"/> one to one (LLD-2.2).
/// Checks the body before any header (API conventions: body validation precedes the key binder): a missing member is
/// <c>Required</c>; an enum member that is not a defined name (a number in a string, an unknown name) is <c>Invalid</c>;
/// an <c>expenseLabel</c> with an Indemnity payment is <c>Invalid</c> (mirrors <c>ck_pay_label</c>; the Domain treats it as
/// a programming error). Every refusal is an <see cref="ApiErrors.ValidationFailed"/> value; no submitted value is echoed.
/// </summary>
internal static class PaymentRequestMapping
{
    /// <summary>The field names of the body, as written on the wire.</summary>
    public const string CostTypeField = "costType";
    public const string PayeeTypeField = "payeeType";
    public const string PayeeIdField = "payeeId";
    public const string ExpenseLabelField = "expenseLabel";
    public const string GrossAmountField = "grossAmount";

    /// <summary>Checks the bound body and maps it.</summary>
    /// <param name="request">The bound body (never null: a null JSON body does not bind).</param>
    /// <returns>The instruction, or the 400 <c>VALIDATION_FAILED</c> naming every wrong member.</returns>
    public static Result<PaymentInstruction> ToInstruction(PaymentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<FieldError> errors = [];
        var costType = ParseName<CostType>(request.CostType, CostTypeField, errors);
        var payeeType = ParseName<PayeeType>(request.PayeeType, PayeeTypeField, errors);
        if (request.PayeeId == Guid.Empty)
        {
            errors.Add(new FieldError(PayeeIdField, ValidationRules.Required));
        }

        ExpenseLabel? label = null;
        if (request.ExpenseLabel is not null)
        {
            label = ParseName<ExpenseLabel>(request.ExpenseLabel, ExpenseLabelField, errors);
            if (label is not null && costType == CostType.Indemnity)
            {
                errors.Add(new FieldError(ExpenseLabelField, ValidationRules.Invalid));
            }
        }

        if (request.GrossAmount is null)
        {
            errors.Add(new FieldError(GrossAmountField, ValidationRules.Required));
        }

        return errors.Count > 0
            ? Result<PaymentInstruction>.Failure(ApiErrors.ValidationFailed(errors))
            : Result<PaymentInstruction>.Success(new PaymentInstruction(
                costType!.Value, payeeType!.Value, request.PayeeId, label, request.GrossAmount!, request.RetryOfPaymentNumber));
    }

    // A defined member name only (case-insensitive, as the JSON converter reads names): never a number, never an unknown name.
    private static T? ParseName<T>(string? raw, string field, List<FieldError> errors)
        where T : struct, Enum
    {
        if (raw is null)
        {
            errors.Add(new FieldError(field, ValidationRules.Required));
            return null;
        }

        foreach (var name in Enum.GetNames<T>())
        {
            if (string.Equals(name, raw, StringComparison.OrdinalIgnoreCase))
            {
                return Enum.Parse<T>(name);
            }
        }

        errors.Add(new FieldError(field, ValidationRules.Invalid));
        return null;
    }
}
