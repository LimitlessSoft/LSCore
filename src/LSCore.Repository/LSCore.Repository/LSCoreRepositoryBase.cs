using LSCore.Exceptions;
using LSCore.Repository.Contracts;

namespace LSCore.Repository;

public class LSCoreRepositoryBase<TEntity>(ILSCoreDbContext dbContext)
	: ILSCoreRepositoryBase<TEntity>
	where TEntity : LSCoreEntity
{
	public virtual TEntity Get(long id) => GetOrDefault(id) ?? throw new LSCoreNotFoundException();

	public virtual TEntity? GetOrDefault(long id) =>
		dbContext.Set<TEntity>().FirstOrDefault(x => x.IsActive && x.Id == id);

	public virtual IQueryable<TEntity> GetMultiple() =>
		dbContext.Set<TEntity>().Where(x => x.IsActive);

	public virtual void Insert(TEntity entity) => Insert([entity]);

	public virtual void Insert(IEnumerable<TEntity> entities)
	{
		var lsCoreEntities = entities.ToList();

		foreach (var entity in lsCoreEntities)
		{
			entity.CreatedAt = DateTime.UtcNow;
			entity.IsActive = true;
		}

		dbContext.Set<TEntity>().AddRange(lsCoreEntities);
		dbContext.SaveChanges();
	}

	public virtual void Update(TEntity entity) => Update([entity]);

	public virtual void Update(IEnumerable<TEntity> entities)
	{
		var lsCoreEntities = entities.ToList();

		foreach (var entity in lsCoreEntities)
			entity.UpdatedAt = DateTime.UtcNow;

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

		foreach (var entity in lsCoreEntities)
		{
			entity.UpdatedAt = DateTime.UtcNow;
			entity.IsActive = false;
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
