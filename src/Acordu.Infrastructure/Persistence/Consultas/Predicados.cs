using System.Linq.Expressions;

namespace Acordu.Infrastructure.Persistence.Consultas;

/// <summary>Junta condições montadas em laço, que o <c>Where</c> encadeado só sabe juntar por E.</summary>
internal static class Predicados
{
    public static Expression<Func<T, bool>> E<T>(this Expression<Func<T, bool>> a, Expression<Func<T, bool>> b) =>
        Juntar(a, b, Expression.AndAlso);

    public static Expression<Func<T, bool>> Ou<T>(this Expression<Func<T, bool>> a, Expression<Func<T, bool>> b) =>
        Juntar(a, b, Expression.OrElse);

    private static Expression<Func<T, bool>> Juntar<T>(
        Expression<Func<T, bool>> a, Expression<Func<T, bool>> b, Func<Expression, Expression, Expression> como)
    {
        var parametro = a.Parameters[0];
        var corpo = new TrocaDeParametro(b.Parameters[0], parametro).Visit(b.Body);
        return Expression.Lambda<Func<T, bool>>(como(a.Body, corpo), parametro);
    }

    private sealed class TrocaDeParametro(ParameterExpression de, ParameterExpression para) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == de ? para : base.VisitParameter(node);
    }
}
