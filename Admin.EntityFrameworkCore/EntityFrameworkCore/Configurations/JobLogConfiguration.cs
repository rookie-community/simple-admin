using Volo.Abp.EntityFrameworkCore.Modeling;
using Admin.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Admin.EntityFrameworkCore.Configurations;

public class JobLogConfiguration : IEntityTypeConfiguration<JobLog>
{
    public void Configure(EntityTypeBuilder<JobLog> builder)
    {
        builder.ToTable($"{AdminConsts.DbTablePrefix}JobLogs", t => t.HasComment("定时任务执行日志表"));

        builder.HasKey(x => x.Id);
        builder.ConfigureByConvention();

        builder.Property(x => x.Id).HasComment("日志Id（主键）");
        builder.Property(x => x.JobConfigId).HasComment("任务配置Id（外键关联 JobConfig.Id，配置删除时日志级联删除）");
        builder.Property(x => x.FireInstanceId).IsRequired().HasMaxLength(128).HasComment("触发实例Id（Quartz 每次触发的唯一标识）");
        builder.Property(x => x.Status).HasComment("执行状态（0=运行中，1=成功，2=失败，3=已取消）");
        builder.Property(x => x.StartTime).HasComment("开始执行时间（UTC）");
        builder.Property(x => x.EndTime).HasComment("结束执行时间（UTC）");
        builder.Property(x => x.DurationMs).HasComment("执行耗时（毫秒）");
        builder.Property(x => x.ErrorMessage).HasMaxLength(2000).HasComment("异常信息（成功时为空）");
        builder.Property(x => x.CreationTime).HasComment("创建时间（UTC）");
        builder.Property(x => x.CreatorId).HasComment("创建者Id");

        // 开始与结束两次写入按触发标识定位同一行，必须唯一
        builder.HasIndex(x => x.FireInstanceId).IsUnique();

        // 外键关联配置表，删除任务时日志随数据库级联一并删除
        builder.HasOne<JobConfig>()
            .WithMany()
            .HasForeignKey(x => x.JobConfigId)
            .OnDelete(DeleteBehavior.Cascade);

        // 日志页固定按「任务配置 + 开始时间倒序」翻页
        builder.HasIndex(x => new { x.JobConfigId, x.StartTime });
    }
}
