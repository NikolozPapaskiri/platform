using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Platform.Kernel.Persistence;

/// <summary>
/// EF Core builds a model once per context type and shares it across the process. Our model also depends
/// on which packs are enabled, so that is part of the key: otherwise the first context created would
/// decide the tables for every other one (the tests run several combinations in one process).
/// </summary>
internal sealed class EntityMappingModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) =>
        (context.GetType(), designTime, (context as PlatformDbContext)?.EntityMappingKey);
}
