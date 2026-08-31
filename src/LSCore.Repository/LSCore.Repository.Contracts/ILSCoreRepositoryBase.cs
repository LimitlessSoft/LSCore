namespace LSCore.Repository.Contracts;

public interface ILSCoreRepositoryBase<TEntity>
	where TEntity : LSCoreEntity
{
	TEntity Get(long id);
	TEntity? GetOrDefault(long id);
	IQueryable<TEntity> GetMultiple();
	void Insert(TEntity entity);
	void Insert(IEnumerable<TEntity> entities);
	void Update(TEntity entity);
	void Update(IEnumerable<TEntity> entities);
	void UpdateOrInsert(TEntity entity);

	/// <summary>
	/// Marks the entity inactive. Already inactive entities are left untouched, so the call is
	/// idempotent. Throws <c>LSCoreNotFoundException</c> when no row with <paramref name="id" />
	/// exists, whether it is active or not.
	/// </summary>
	void SoftDelete(long id);

	/// <summary>
	/// Removes the row permanently, regardless of whether it is still active, so a soft-deleted
	/// entity can be purged by id. Throws <c>LSCoreNotFoundException</c> when no row with
	/// <paramref name="id" /> exists.
	/// </summary>
	void HardDelete(long id);

	/// <summary>
	/// Marks the entity inactive. An already inactive entity is left untouched.
	/// </summary>
	void SoftDelete(TEntity entity);

	/// <summary>
	/// Removes the entity permanently, regardless of whether it is still active.
	/// </summary>
	void HardDelete(TEntity entity);

	/// <summary>
	/// Marks every entity inactive. Already inactive entities are left untouched, so the call is
	/// idempotent. Throws <c>LSCoreNotFoundException</c> when any of <paramref name="ids" /> has
	/// no row, whether it is active or not.
	/// </summary>
	void SoftDelete(IEnumerable<long> ids);

	/// <summary>
	/// Removes the rows permanently, regardless of whether they are still active, so soft-deleted
	/// entities can be purged by id. Throws <c>LSCoreNotFoundException</c> when any of
	/// <paramref name="ids" /> has no row.
	/// </summary>
	void HardDelete(IEnumerable<long> ids);

	/// <summary>
	/// Marks every entity inactive. Already inactive entities are left untouched.
	/// </summary>
	void SoftDelete(IEnumerable<TEntity> entities);

	/// <summary>
	/// Removes the entities permanently, regardless of whether they are still active.
	/// </summary>
	void HardDelete(IEnumerable<TEntity> entities);
}
