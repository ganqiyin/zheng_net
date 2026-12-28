using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Zheng.Common;

namespace Zheng.Data;

/// <summary>
/// 通用基础服务，对应 com.zheng.common.base.BaseServiceImpl。
/// 通过 EF Core 提供 insertSelective / updateByPrimaryKeySelective /
/// deleteByPrimaryKeys / selectByExampleForOffsetPage / countByExample 等能力。
/// </summary>
public abstract class BaseService<TEntity> where TEntity : class
{
    private static readonly ConcurrentDictionary<Type, EntityMeta> MetaCache = new();

    protected readonly ZhengDbContext Db;
    protected DbSet<TEntity> Set => Db.Set<TEntity>();

    protected BaseService(ZhengDbContext db)
    {
        Db = db;
    }

    private sealed class EntityMeta
    {
        public PropertyInfo KeyProperty;
        public string KeyColumnName;
        public List<PropertyInfo> MappableProperties;
    }

    private static EntityMeta GetMeta()
    {
        return MetaCache.GetOrAdd(typeof(TEntity), t =>
        {
            var props = t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.CanWrite && !Attribute.IsDefined(p, typeof(NotMappedAttribute)))
                .ToList();
            var key = props.FirstOrDefault(p => Attribute.IsDefined(p, typeof(KeyAttribute)))
                      ?? props.FirstOrDefault(p => string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase))
                      ?? props.First();
            var keyCol = key.GetCustomAttribute<ColumnAttribute>()?.Name ?? key.Name;
            return new EntityMeta
            {
                KeyProperty = key,
                KeyColumnName = keyCol,
                MappableProperties = props
            };
        });
    }

    protected int GetKeyValue(TEntity entity)
    {
        var key = GetMeta().KeyProperty.GetValue(entity);
        return key == null ? 0 : Convert.ToInt32(key);
    }

    protected void SetKeyValue(TEntity entity, int id)
    {
        var key = GetMeta().KeyProperty;
        var targetType = Nullable.GetUnderlyingType(key.PropertyType) ?? key.PropertyType;
        key.SetValue(entity, Convert.ChangeType(id, targetType));
    }

    public virtual async Task<List<TEntity>> SelectByOffsetAsync(
        int offset = 0, int limit = 10,
        Expression<Func<TEntity, bool>> where = null,
        string sort = null, string order = null)
    {
        if (offset < 0) offset = 0;
        if (limit <= 0) limit = 10;
        if (limit > 1000) limit = 1000;
        var query = Set.AsNoTracking().AsQueryable();
        if (where != null) query = query.Where(where);
        query = ApplySort(query, sort, order);
        return await query.Skip(offset).Take(limit).ToListAsync();
    }

    public virtual async Task<List<TEntity>> SelectListAsync(
        Expression<Func<TEntity, bool>> where = null,
        string sort = null, string order = null)
    {
        var query = Set.AsNoTracking().AsQueryable();
        if (where != null) query = query.Where(where);
        query = ApplySort(query, sort, order);
        return await query.ToListAsync();
    }

    public virtual async Task<long> CountAsync(Expression<Func<TEntity, bool>> where = null)
    {
        return where == null ? await Set.LongCountAsync() : await Set.LongCountAsync(where);
    }

    public virtual async Task<TEntity> SelectFirstAsync(
        Expression<Func<TEntity, bool>> where = null,
        string sort = null, string order = null)
    {
        var query = Set.AsNoTracking().AsQueryable();
        if (where != null) query = query.Where(where);
        query = ApplySort(query, sort, order);
        return await query.FirstOrDefaultAsync();
    }

    public virtual async Task<TEntity> SelectByPrimaryKeyAsync(int id)
    {
        return await Set.AsNoTracking().FirstOrDefaultAsync(BuildKeyPredicate(id));
    }

    /// <summary>插入（实体未赋值字段使用 CLR 默认值/初始值，对应 insertSelective 语义）</summary>
    public virtual async Task<int> InsertSelectiveAsync(TEntity entity)
    {
        Set.Add(entity);
        return await Db.SaveChangesAsync();
    }

    /// <summary>插入并返回自增主键</summary>
    public virtual async Task<TEntity> InsertAndReturnAsync(TEntity entity)
    {
        Set.Add(entity);
        await Db.SaveChangesAsync();
        return entity;
    }

    /// <summary>按主键选择性更新：仅覆盖传入的非 null 属性，对应 MyBatis updateByPrimaryKeySelective</summary>
    public virtual async Task<int> UpdateByPrimaryKeySelectiveAsync(TEntity incoming)
    {
        var meta = GetMeta();
        var id = GetKeyValue(incoming);
        var existing = await Set.FirstOrDefaultAsync(BuildKeyPredicate(id));
        if (existing == null) return 0;
        foreach (var prop in meta.MappableProperties)
        {
            if (prop == meta.KeyProperty) continue;
            var value = prop.GetValue(incoming);
            if (value == null) continue;
            prop.SetValue(existing, value);
        }
        Db.Entry(existing).State = EntityState.Modified;
        return await Db.SaveChangesAsync();
    }

    public virtual async Task<int> UpdateByPrimaryKeyAsync(TEntity incoming)
    {
        var id = GetKeyValue(incoming);
        SetKeyValue(incoming, id);
        Db.Entry(incoming).State = EntityState.Modified;
        return await Db.SaveChangesAsync();
    }

    public virtual async Task<int> DeleteByPrimaryKeyAsync(int id)
    {
        var existing = await Set.FindAsync(id);
        if (existing == null) return 0;
        Set.Remove(existing);
        return await Db.SaveChangesAsync();
    }

    /// <summary>批量删除，ids 支持 "1-2-3"（原项目分隔符）与 "1,2,3"</summary>
    public virtual async Task<int> DeleteByPrimaryKeysAsync(string ids)
    {
        if (string.IsNullOrWhiteSpace(ids)) return 0;
        var count = 0;
        foreach (var part in ids.Split(new[] { '-', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, out var id)) continue;
            count += await DeleteByPrimaryKeyAsync(id);
        }
        return count;
    }

    private Expression<Func<TEntity, bool>> BuildKeyPredicate(int id)
    {
        var meta = GetMeta();
        var param = Expression.Parameter(typeof(TEntity), "x");
        var keyType = Nullable.GetUnderlyingType(meta.KeyProperty.PropertyType) ?? meta.KeyProperty.PropertyType;
        Expression body;
        var access = Expression.Property(param, meta.KeyProperty);
        if (meta.KeyProperty.PropertyType == keyType)
            body = Expression.Equal(access, Expression.Constant(Convert.ChangeType(id, keyType), keyType));
        else
            body = Expression.Equal(access, Expression.Convert(Expression.Constant(Convert.ChangeType(id, keyType), keyType), meta.KeyProperty.PropertyType));
        return Expression.Lambda<Func<TEntity, bool>>(body, param);
    }

    private IQueryable<TEntity> ApplySort(IQueryable<TEntity> query, string sort, string order)
    {
        var meta = GetMeta();
        if (!string.IsNullOrWhiteSpace(sort))
        {
            var prop = meta.MappableProperties.FirstOrDefault(p =>
                string.Equals(p.Name, sort, StringComparison.OrdinalIgnoreCase) ||
                string.Equals((p.GetCustomAttribute<ColumnAttribute>()?.Name ?? ""), sort, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(StringUtil.HumpToLine(p.Name), sort, StringComparison.OrdinalIgnoreCase));
            if (prop != null)
            {
                var desc = string.Equals(order, "desc", StringComparison.OrdinalIgnoreCase);
                var lambda = BuildOrderLambda(prop);
                return desc ? query.OrderByDescending(lambda) : query.OrderBy(lambda);
            }
        }
        // 未指定排序或排序字段非法时按主键升序，保证分页结果稳定
        return query.OrderBy(BuildOrderLambda(meta.KeyProperty));
    }

    private static Expression<Func<TEntity, object>> BuildOrderLambda(System.Reflection.PropertyInfo prop)
    {
        var param = Expression.Parameter(typeof(TEntity), "x");
        var body = Expression.Property(param, prop);
        return Expression.Lambda<Func<TEntity, object>>(Expression.Convert(body, typeof(object)), param);
    }
}
