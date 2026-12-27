using Volo.Abp.EntityFrameworkCore.Modeling;
using Admin.EntityFrameworkCore.SeedData;
using Admin.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Admin.EntityFrameworkCore.Configurations;

public class JobConfigConfiguration : IEntityTypeConfiguration<JobConfig>
{
    public void Configure(EntityTypeBuilder<JobConfig> builder)
    {
        builder.ToTable($"{AdminConsts.DbTablePrefix}JobConfigs", t => t.HasComment("定时任务配置表"));

        builder.HasKey(x => x.Id);
        builder.ConfigureByConvention();

        builder.Property(x => x.Id).HasComment("任务配置Id（主键）");
        builder.Property(x => x.JobName).IsRequired().HasMaxLength(64).HasComment("任务名称（Quartz JobKey 名称，全局唯一，创建后不可修改）");
        builder.Property(x => x.DisplayName).IsRequired().HasMaxLength(64).HasComment("任务显示名称");
        builder.Property(x => x.JobGroup).IsRequired().HasMaxLength(64).HasComment("任务分组（Quartz JobKey / TriggerKey 分组）");
        builder.Property(x => x.JobType).IsRequired().HasMaxLength(256).HasComment("任务实现类全名（Admin.Quartz 程序集内实现 IJob 的类）");
        builder.Property(x => x.CronExpression).IsRequired().HasMaxLength(128).HasComment("Cron 表达式（Quartz 格式）");
        builder.Property(x => x.Description).HasMaxLength(256).HasComment("任务描述");
        builder.Property(x => x.IsEnabled).HasComment("是否启用（停用后从调度器移除，不再触发）");
        builder.Property(x => x.CreationTime).HasComment("创建时间（UTC）");
        builder.Property(x => x.CreatorId).HasComment("创建者Id");

        // JobKey 的名称全局唯一，因此不再用 (Group, Name) 复合唯一
        builder.HasIndex(x => x.JobName).IsUnique();

        // 内置示例任务，只在建库时写入一次（见 JobSeedData）
        builder.HasData(JobSeedData.JobConfigs);
    }
}
