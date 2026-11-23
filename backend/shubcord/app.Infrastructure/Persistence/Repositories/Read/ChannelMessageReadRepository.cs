using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Application.Pagination;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories.Read;

internal sealed class ChannelMessageReadRepository(AppDbContext dbContext) : IChannelMessageReadRepository
{
    public async Task<IReadOnlyList<ChannelMessageRecord>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        CursorPageQuery page)
    {
        return await dbContext.Messages
            .AsNoTracking()
            .Where(message => message.ServerId == serverId && message.ChannelId == channelId)
            .ApplyCursorPage(page, message => message.CreatedAt, message => message.Id)
            .Join(
                dbContext.UserProfiles.AsNoTracking(),
                message => message.AuthorId,
                profile => profile.Id,
                (message, profile) => new ChannelMessageRecord(
                    message.Id,
                    message.ChannelId,
                    message.ServerId,
                    message.AuthorId,
                    profile.DisplayName,
                    message.Body,
                    message.CreatedAt,
                    message.EditedAt,
                    message.DeletedAt,
                    message.Revision))
            .ToListAsync(page.Token);
    }
}
