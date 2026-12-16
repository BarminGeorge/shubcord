using FluentValidation;

namespace app.WebAPI.Validation;

internal sealed class MessageKeyValidator : AbstractValidator<string>
{
    public MessageKeyValidator() => RuleFor(key => key)
        .Matches(@"\A[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-4[0-9a-fA-F]{3}-[89aAbB][0-9a-fA-F]{3}-[0-9a-fA-F]{12}\z")
        .WithMessage("Idempotency-Key must be a UUID v4.");
}
