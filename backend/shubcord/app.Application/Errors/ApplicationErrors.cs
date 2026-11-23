using app.Domain.Errors;

namespace app.Application.Errors;

public static class ApplicationErrors
{
    public static readonly DomainError AuthenticationRequired = new("auth.required", "Требуется вход", DomainErrorKind.AccessDenied);

    public static readonly DomainError ResourceNotFound = new("resource.not_found", "Ресурс не найден", DomainErrorKind.NotFound);

    public static readonly DomainError InviteNotFound = new("invite.not_found", "Приглашение не найдено", DomainErrorKind.NotFound);
    public static readonly DomainError InviteCodeGenerationFailed = new("invite.code_generation_failed", "Не удалось сгенерировать код приглашения", DomainErrorKind.Unknown);

    public static readonly DomainError ChannelNameTaken = new("channel.name_taken", "Канал с таким именем уже существует", DomainErrorKind.Duplicate);

    public static readonly DomainError MembershipAlreadyExists = new("member.already_exists", "Пользователь уже состоит в сервере", DomainErrorKind.Duplicate);
    public static readonly DomainError UserProfileCreationConflict = new("user_profile.creation_conflict", "Профиль уже создан", DomainErrorKind.Duplicate);
    public static readonly DomainError PersistenceConflict = new("persistence.conflict", "Конфликт данных при сохранении", DomainErrorKind.Unknown);

    public static readonly DomainError InvalidCursor = new("cursor.invalid", "Некорректный cursor", DomainErrorKind.Validation);
}
