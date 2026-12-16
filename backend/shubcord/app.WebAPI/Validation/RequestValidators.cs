using app.WebAPI.Controllers;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace app.WebAPI.Validation;

internal static class RequestValidators
{
    internal static void AddRequestValidators(this IServiceCollection services)
    {
        services.AddSingleton<MessageKeyValidator>();
        services.AddSingleton<IValidator, NameValidator>();
        services.AddSingleton<IValidator, InviteValidator>();
        services.AddSingleton<IValidator, PageValidator>();
        services.AddSingleton<IValidator, SendMessageValidator>();
        services.AddSingleton<IValidator, ChatMessageValidator>();
        services.AddSingleton<IValidator, EditMessageValidator>();
        services.AddSingleton<IValidator, DeleteMessageValidator>();
    }

    private sealed class NameValidator : AbstractValidator<NameRequest>
    {
        public NameValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
    }

    private sealed class InviteValidator : AbstractValidator<InvitesController.JoinInviteRequest>
    {
        public InviteValidator() => RuleFor(x => x.Code).NotEmpty().MaximumLength(255);
    }

    private sealed class PageValidator : AbstractValidator<PageQuery>
    {
        public PageValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 100).OverridePropertyName("limit");
    }

    private sealed class SendMessageValidator : AbstractValidator<MessagesController.SendMessageBody>
    {
        public SendMessageValidator() => RuleFor(x => x.Body).MessageText();
    }

    private sealed class ChatMessageValidator : AbstractValidator<ChatController.SendMessageRequest>
    {
        public ChatMessageValidator() => RuleFor(x => x.Body).MessageText();
    }

    private sealed class EditMessageValidator : AbstractValidator<MessagesController.EditMessageBody>
    {
        public EditMessageValidator()
        {
            RuleFor(x => x.Body).MessageText();
            RuleFor(x => x.ExpectedRevision).GreaterThan(0);
        }
    }

    private sealed class DeleteMessageValidator : AbstractValidator<MessagesController.DeleteMessageQuery>
    {
        public DeleteMessageValidator() =>
            RuleFor(x => x.ExpectedRevision).GreaterThan(0).OverridePropertyName("expectedRevision");
    }

    private static void MessageText<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(4000);
}
