using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Repositories.Write;
using app.Domain.Messages;
using FluentResults;

namespace app.Application.Commands;

public sealed class MessageCommands(
    IMessageRepository messages,
    IAccessService accessService,
    ICurrentUserProfile currentUser,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IMessageCommands
{
    public async Task<Result<Message>> SendAsync(Guid serverId, Guid channelId, string body, CancellationToken ct)
    {
        var access = await accessService.EnsureChannelMemberAsync(serverId, channelId, ct);
        if (access.IsFailed)
            return Result.Fail<Message>(access.Errors);

        var normalizedBody = (body ?? string.Empty).Trim();

        var user = await currentUser.GetUserIdAsync(ct);
        if (user.IsFailed)
            return Result.Fail<Message>(user.Errors);

        var message = Message.Create(
            Guid.NewGuid(),
            serverId,
            channelId,
            user.Value,
            normalizedBody,
            timeProvider.GetUtcNow());

        messages.Add(message);

        return await unitOfWork.SaveAsync(message, ct);
    }

    public async Task<Result<Message>> EditAsync(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        int expectedRevision,
        string body,
        CancellationToken ct)
    {
        var access = await accessService.GetMessageForModificationAsync(serverId, channelId, messageId, ct);
        if (access.IsFailed)
            return access;

        var message = access.Value;
        var normalizedBody = (body ?? string.Empty).Trim();

        var updated = message.Edit(expectedRevision, normalizedBody, timeProvider.GetUtcNow());
        if (updated.IsFailed)
            return Result.Fail<Message>(updated.Errors);

        messages.Update(message, expectedRevision);

        // expectedRevision уже проверяет версию сообщения. Одновременная правка
        // одного сообщения одним пользователем маловероятна, поэтому отдельно
        // конфликт записи не обрабатываем.
        return await unitOfWork.SaveAsync(message, ct);
    }

    public async Task<Result> DeleteAsync(Guid serverId, Guid channelId, Guid messageId, int expectedRevision, CancellationToken ct)
    {
        var access = await accessService.GetMessageForModificationAsync(serverId, channelId, messageId, ct);
        if (access.IsFailed)
            return Result.Fail(access.Errors);

        var message = access.Value;
        var deleted = message.Delete(expectedRevision, timeProvider.GetUtcNow());
        if (deleted.IsFailed)
            return deleted;

        messages.Update(message, expectedRevision);

        // Одновременное удаление одного сообщения маловероятно; версию проверяет
        // expectedRevision, конфликт записи уйдёт в общий обработчик ошибок.
        return await unitOfWork.SaveChangesAsync(ct);
    }
}
