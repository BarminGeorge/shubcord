using System.Linq.Expressions;
using app.Application.Pagination;

namespace app.Infrastructure.Persistence;

internal static class CursorQueryExtensions
{
    public static IQueryable<T> ApplyCursorPage<T>(
        this IQueryable<T> query,
        CursorPageQuery page,
        Expression<Func<T, DateTimeOffset>> cursorAt,
        Expression<Func<T, Guid>> cursorId)
    {
        if (page.After is { } after)
            query = query.Where(After(cursorAt, cursorId, after));

        return query
            .OrderByDescending(cursorAt)
            .ThenByDescending(cursorId)
            .Take(Math.Max(page.Take, 0));
    }

    private static Expression<Func<T, bool>> After<T>(
        Expression<Func<T, DateTimeOffset>> cursorAt,
        Expression<Func<T, Guid>> cursorId,
        (DateTimeOffset CursorAt, Guid Id) after)
    {
        var parameter = Expression.Parameter(typeof(T), "item");

        var cursorAtValue = ReplaceParameter(cursorAt.Body, cursorAt.Parameters[0], parameter);
        var cursorIdValue = ReplaceParameter(cursorId.Body, cursorId.Parameters[0], parameter);

        var values = Expression.Constant(new CursorValues(after.CursorAt, after.Id));
        var afterAt = Expression.Property(values, nameof(CursorValues.CursorAt));
        var afterId = Expression.Property(values, nameof(CursorValues.Id));

        var earlier = Expression.LessThan(cursorAtValue, afterAt);
        var sameTime = Expression.Equal(cursorAtValue, afterAt);
        var earlierId = Expression.LessThan(cursorIdValue, afterId);

        return Expression.Lambda<Func<T, bool>>(
            Expression.OrElse(earlier, Expression.AndAlso(sameTime, earlierId)),
            parameter);
    }

    private static Expression ReplaceParameter(
        Expression body,
        ParameterExpression source,
        ParameterExpression target)
    {
        return new ParameterReplacer(source, target).Visit(body)!;
    }

    private sealed class ParameterReplacer(ParameterExpression source, ParameterExpression target)
        : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            return node == source ? target : base.VisitParameter(node);
        }
    }

    private sealed record CursorValues(DateTimeOffset CursorAt, Guid Id);
}
