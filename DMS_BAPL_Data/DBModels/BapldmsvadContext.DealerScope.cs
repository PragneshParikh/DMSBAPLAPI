using System;
using System.Linq;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Data.DBModels;

public partial class BapldmsvadContext
{
    public bool IsDealerScopeActive => _dealerDataScope?.IsRestricted == true;

    public string[] DealerScopeCodes =>
        _dealerDataScope?.DealerCodes.ToArray() ?? Array.Empty<string>();

    private void ConfigureDealerScopeFilters(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (entityType.IsOwned() || entityType.ClrType == typeof(BgEmployeeMaster) ||
                entityType.ClrType == typeof(AspNetUser) ||
                entityType.ClrType == typeof(ApplicationUser))
            {
                continue;
            }

            if (entityType.ClrType == typeof(B2BHistoricalJobCard))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .HasQueryFilter(BuildDealerCodeFilter(entityType.ClrType, "BaplServiceLocationCode"));
                continue;
            }

            var codeProperty = entityType.FindProperty("DealerCode") ??
                               entityType.FindProperty("Dealercode");
            if (codeProperty?.ClrType == typeof(string))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .HasQueryFilter(BuildDealerCodeFilter(entityType.ClrType, codeProperty.Name));
                continue;
            }

            var dealerIdProperty = entityType.FindProperty("DealerId");
            var idType = dealerIdProperty == null
                ? null
                : Nullable.GetUnderlyingType(dealerIdProperty.ClrType) ?? dealerIdProperty.ClrType;
            if (idType == typeof(int) || idType == typeof(long))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .HasQueryFilter(BuildDealerIdFilter(entityType.ClrType, dealerIdProperty!.Name, idType));
            }
            else if (idType == typeof(string) && entityType.ClrType == typeof(ChassisDetail))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .HasQueryFilter(BuildDealerCodeFilter(entityType.ClrType, dealerIdProperty!.Name));
            }
        }
    }

    private LambdaExpression BuildDealerCodeFilter(Type entityType, string propertyName)
    {
        var entity = Expression.Parameter(entityType, "entity");
        var code = Expression.Call(
            typeof(EF),
            nameof(EF.Property),
            new[] { typeof(string) },
            entity,
            Expression.Constant(propertyName));
        var contains = Expression.Call(
            typeof(Enumerable),
            nameof(Enumerable.Contains),
            new[] { typeof(string) },
            Expression.Property(Expression.Constant(this), nameof(DealerScopeCodes)),
            code);
        var active = Expression.Property(Expression.Constant(this), nameof(IsDealerScopeActive));
        return Expression.Lambda(Expression.OrElse(
            Expression.Not(active),
            contains), entity);
    }

    private LambdaExpression BuildDealerIdFilter(Type entityType, string propertyName, Type idType)
    {
        var entity = Expression.Parameter(entityType, "entity");
        var propertyType = entityType.GetProperty(propertyName)?.PropertyType ?? idType;
        var property = Expression.Call(
            typeof(EF),
            nameof(EF.Property),
            new[] { propertyType },
            entity,
            Expression.Constant(propertyName));
        var nullable = Nullable.GetUnderlyingType(propertyType) != null;
        Expression value = nullable ? Expression.Property(property, "Value") : property;
        var dealer = Expression.Parameter(typeof(DealerMaster), "dealer");
        Expression dealerId = Expression.Call(
            typeof(EF),
            nameof(EF.Property),
            new[] { typeof(int) },
            dealer,
            Expression.Constant(nameof(DealerMaster.Id)));
        if (idType == typeof(long))
            dealerId = Expression.Convert(dealerId, typeof(long));

        var code = Expression.Call(
            typeof(EF),
            nameof(EF.Property),
            new[] { typeof(string) },
            dealer,
            Expression.Constant(nameof(DealerMaster.Dealercode)));
        var codeAllowed = Expression.Call(
            typeof(Enumerable),
            nameof(Enumerable.Contains),
            new[] { typeof(string) },
            Expression.Property(Expression.Constant(this), nameof(DealerScopeCodes)),
            code);
        var dealerMatches = Expression.Lambda(
            Expression.AndAlso(Expression.Equal(dealerId, value), codeAllowed),
            dealer);
        var any = typeof(Queryable).GetMethods()
            .Single(method => method.Name == nameof(Queryable.Any) && method.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(DealerMaster));
        Expression scopedMatch = Expression.Call(
            any,
            Expression.Property(Expression.Constant(this), nameof(DealerMasters)),
            Expression.Quote(dealerMatches));
        if (nullable)
        {
            var hasValue = Expression.Property(property, "HasValue");
            scopedMatch = Expression.AndAlso(hasValue, scopedMatch);
        }

        var active = Expression.Property(Expression.Constant(this), nameof(IsDealerScopeActive));
        return Expression.Lambda(Expression.OrElse(Expression.Not(active), scopedMatch), entity);
    }

}
