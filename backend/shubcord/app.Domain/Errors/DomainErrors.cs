namespace app.Domain.Errors;

public static class DomainErrors
{
    public static readonly DomainError MembershipRequired = new("server.membership_required", "Пользователь не является участником сервера", DomainErrorKind.MembershipRequired);
    public static readonly DomainError OwnerRequired = new("server.owner_required", "Действие доступно только владельцу сервера", DomainErrorKind.AccessDenied);
    public static readonly DomainError MessageNotAuthor = new("message.not_author", "Действие доступно только автору сообщения", DomainErrorKind.AccessDenied);

    public static readonly DomainError MessageDeleted = new("message.deleted", "Сообщение удалено", DomainErrorKind.InvalidState);
    public static readonly DomainError OwnerCannotLeave = new("member.owner_cannot_leave", "Владелец сервера не может покинуть его", DomainErrorKind.BusinessRuleViolation);
    public static readonly DomainError ChannelNameTaken = new("channel.name_taken", "Канал с таким именем уже существует", DomainErrorKind.Duplicate);

    public static readonly DomainError InviteNotFound = new("invite.not_found", "Приглашение не найдено", DomainErrorKind.NotFound);
    public static readonly DomainError InviteExpired = new("invite.expired", "Срок действия приглашения истёк", DomainErrorKind.Expired);
    public static readonly DomainError InviteExhausted = new("invite.exhausted", "Лимит использований приглашения исчерпан", DomainErrorKind.InvalidState);
    public static readonly DomainError InviteCodeGenerationFailed = new("invite.code_generation_failed", "Не удалось сгенерировать код приглашения", DomainErrorKind.Unknown);

    public static readonly DomainError MessageVersionConflict = new("message.version_conflict", "Сообщение уже изменили", DomainErrorKind.VersionConflict);
    public static readonly DomainError InvalidCursor = new("validation_error", "Некорректный cursor", DomainErrorKind.Validation);
    public static readonly DomainError ServerNameInvalid = new("validation_error", "Название сервера должно быть от 1 до 100 символов", DomainErrorKind.Validation);
    public static readonly DomainError ChannelNameInvalid = new("validation_error", "Название канала должно быть от 1 до 100 символов", DomainErrorKind.Validation);
    public static readonly DomainError MessageBodyInvalid = new("validation_error", "Текст сообщения не может быть пустым", DomainErrorKind.Validation);

    public static readonly DomainError ResourceNotFound = new("resource.not_found", "Ресурс не найден", DomainErrorKind.NotFound);
}
