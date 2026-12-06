using LSCore.Exceptions;
using LSCore.Repository.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LSCore.Repository;

/// <summary>
/// Default CRUD implementation over <typeparamref name="TEntity"/>.
/// <para>
/// Audit fields are maintained automatically: <see cref="LSCoreEntity.CreatedAt"/> on insert,
/// <see cref="LSCoreEntity.UpdatedAt"/> on update and soft delete, and -- when
/// <paramref name="currentUserProvider"/> is supplied and resolves to a user --
/// <see cref="LSCoreEntity.CreatedBy"/> and <see cref="LSCoreEntity.UpdatedBy"/> alongside them.
/// Without a provider the <c>*By</c> fields are left to the caller, as before.
/// </para>
/// </summary>
/// <param name="dbContext">The context the entity set is read from and written to.</param>
/// <param name="currentUserProvider">
/// Supplies the user to stamp on the audit fields. Optional; when omitted or when it returns
/// <see langword="null"/>, <c>CreatedBy</c> and <c>UpdatedBy</c> are not written.
/// </param>
/// <param name="timeProvider">
/// Source of the audit timestamps. Optional; defaults to <see cref="TimeProvider.System"/>. Pass a
/// fake one to make timestamps assertable in tests.
/// </param>
public class LSCoreRepositoryBase<TEntity>(
	ILSCoreDbContext dbContext,
	ILSCoreCurrentUserProvider? currentUserProvider = null,
	TimeProvider? timeProvider = null
) : ILSCoreRepositoryBase<TEntity>
	where TEntity : LSCoreEntity
{
	/// <summary>
	/// The timestamp written to <see cref="LSCoreEntity.CreatedAt"/> and
	/// <see cref="LSCoreEntity.UpdatedAt"/>.
	/// </summary>
	protected virtual DateTime UtcNow =>
		(timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;

	/// <summary>
	/// The user written to <see cref="LSCoreEntity.CreatedBy"/> and
	/// <see cref="LSCoreEntity.UpdatedBy"/>, or <see langword="null"/> to leave them alone.
	/// </summary>
	protected virtual long? CurrentUserId => currentUserProvider?.CurrentUserId;

	public virtual TEntity Get(long id) => GetOrDefault(id) ?? throw new LSCoreNotFoundException();

	public virtual TEntity? GetOrDefault(long id) =>
		dbContext.Set<TEntity>().FirstOrDefault(x => x.IsActive && x.Id == id);

	public virtual IQueryable<TEntity> GetMultiple() =>
		dbContext.Set<TEntity>().Where(x => x.IsActive);

	public virtual void Insert(TEntity entity) => Insert([entity]);

	public virtual void Insert(IEnumerable<TEntity> entities)
	{
		var lsCoreEntities = entities.ToList();
		var now = UtcNow;
		var currentUserId = CurrentUserId;

		foreach (var entity in lsCoreEntities)
		{
			entity.CreatedAt = now;
			entity.IsActive = true;

			// A CreatedBy the caller already assigned wins -- inserting on behalf of someone
			// other than the current user is a legitimate case (imports, admin-created records),
			// and callers were required to set this field before the provider existed.
			if (currentUserId.HasValue && entity.CreatedBy == default)
				entity.CreatedBy = currentUserId.Value;
		}

		dbContext.Set<TEntity>().AddRange(lsCoreEntities);
		dbContext.SaveChanges();
	}

	public virtual void Update(TEntity entity) => Update([entity]);

	public virtual void Update(IEnumerable<TEntity> entities)
	{
		var lsCoreEntities = entities.ToList();
		var now = UtcNow;
		var currentUserId = CurrentUserId;

		foreach (var entity in lsCoreEntities)
		{
			entity.UpdatedAt = now;

			// Unlike CreatedBy, UpdatedBy carries the previous writer's identifier, so there is no
			// caller-assigned value to preserve -- it always describes the write happening now.
			if (currentUserId.HasValue)
				entity.UpdatedBy = currentUserId.Value;
		}

		dbContext.Set<TEntity>().UpdateRange(lsCoreEntities);
		dbContext.SaveChanges();
	}

	public virtual void UpdateOrInsert(TEntity entity)
	{
		if (entity.Id == 0)
			Insert(entity);
		else
			Update(entity);
	}

	public virtual void SoftDelete(long id) => SoftDelete([id]);

	public virtual void HardDelete(long id) => HardDelete([id]);

	public virtual void SoftDelete(TEntity entity) => SoftDelete([entity]);

	public virtual void HardDelete(TEntity entity) => HardDelete([entity]);

	public virtual void SoftDelete(IEnumerable<long> ids) => SoftDelete(GetForDelete(ids));

	public virtual void HardDelete(IEnumerable<long> ids) => HardDelete(GetForDelete(ids));

	public virtual void SoftDelete(IEnumerable<TEntity> entities)
	{
		var lsCoreEntities = entities.Where(x => x.IsActive).ToList();

		if (lsCoreEntities.Count == 0)
			return;

		var now = UtcNow;
		var currentUserId = CurrentUserId;
		var set = dbContext.Set<TEntity>();

		foreach (var entity in lsCoreEntities)
		{
			// An entity loaded by another context (or built by hand) is not tracked here, so
			// changing it would save nothing. Track it as unchanged first so the changes below
			// are detected as modifications of the existing row. Setting the state rather than
			// calling Attach keeps related entities out of it.
			var entry = set.Entry(entity);
			if (entry.State == EntityState.Detached)
				entry.State = EntityState.Unchanged;

			entity.UpdatedAt = now;
			entity.IsActive = false;

			if (currentUserId.HasValue)
				entity.UpdatedBy = currentUserId.Value;
		}

		dbContext.SaveChanges();
	}

	public virtual void HardDelete(IEnumerable<TEntity> entities)
	{
		dbContext.Set<TEntity>().RemoveRange(entities);
		dbContext.SaveChanges();
	}

	/// <summary>
	/// Loads the entities to delete, ignoring <see cref="LSCoreEntity.IsActive" /> so that an
	/// already soft-deleted row can still be purged or re-deleted. Every requested id must
	/// exist, otherwise <see cref="LSCoreNotFoundException" /> is thrown.
	/// </summary>
	private List<TEntity> GetForDelete(IEnumerable<long> ids)
	{
		var requestedIds = ids.Distinct().ToList();

		if (requestedIds.Count == 0)
			return [];

		var entities = dbContext.Set<TEntity>().Where(x => requestedIds.Contains(x.Id)).ToList();

		if (entities.Count != requestedIds.Count)
			throw new LSCoreNotFoundException();

		return entities;
	}
}
