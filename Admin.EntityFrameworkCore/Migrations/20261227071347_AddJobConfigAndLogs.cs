using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Admin.Migrations
{
    /// <inheritdoc />
    public partial class AddJobConfigAndLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppJobConfigs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, comment: "任务配置Id（主键）"),
                    JobName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false, comment: "任务名称（Quartz JobKey 名称，全局唯一，创建后不可修改）"),
                    DisplayName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false, comment: "任务显示名称"),
                    JobGroup = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false, comment: "任务分组（Quartz JobKey / TriggerKey 分组）"),
                    JobType = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false, comment: "任务实现类全名（Admin.Quartz 程序集内实现 IJob 的类）"),
                    CronExpression = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false, comment: "Cron 表达式（Quartz 格式）"),
                    Description = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true, comment: "任务描述"),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false, comment: "是否启用（停用后从调度器移除，不再触发）"),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false, comment: "创建时间（UTC）"),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true, comment: "创建者Id")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppJobConfigs", x => x.Id);
                },
                comment: "定时任务配置表");

            migrationBuilder.CreateTable(
                name: "AppJobLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, comment: "日志Id（主键）"),
                    JobConfigId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, comment: "任务配置Id（外键关联 JobConfig.Id，配置删除时日志级联删除）"),
                    FireInstanceId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false, comment: "触发实例Id（Quartz 每次触发的唯一标识）"),
                    Status = table.Column<int>(type: "int", nullable: false, comment: "执行状态（0=运行中，1=成功，2=失败，3=已取消）"),
                    StartTime = table.Column<DateTime>(type: "datetime2", nullable: false, comment: "开始执行时间（UTC）"),
                    EndTime = table.Column<DateTime>(type: "datetime2", nullable: true, comment: "结束执行时间（UTC）"),
                    DurationMs = table.Column<long>(type: "bigint", nullable: false, comment: "执行耗时（毫秒）"),
                    ErrorMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true, comment: "异常信息（成功时为空）"),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false, comment: "创建时间（UTC）"),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true, comment: "创建者Id")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppJobLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppJobLogs_AppJobConfigs_JobConfigId",
                        column: x => x.JobConfigId,
                        principalTable: "AppJobConfigs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "定时任务执行日志表");

            migrationBuilder.InsertData(
                table: "AppJobConfigs",
                columns: new[] { "Id", "CreationTime", "CreatorId", "CronExpression", "Description", "DisplayName", "IsEnabled", "JobGroup", "JobName", "JobType" },
                values: new object[,]
                {
                    { new Guid("b1f4c6a2-7d31-4c58-9e2a-6f0d81c3e001"), new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, "0/30 * * * * ?", "示例任务：每 30 秒执行一次，写入一条执行日志", "示例任务", true, "Default", "sample-job", "Admin.Jobs.SampleJob" },
                    { new Guid("b1f4c6a2-7d31-4c58-9e2a-6f0d81c3e002"), new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, "0 0/5 * * * ?", "心跳任务：每 5 分钟记录一次服务心跳日志", "心跳任务", true, "Default", "heartbeat-job", "Admin.Jobs.HeartbeatJob" },
                    { new Guid("b1f4c6a2-7d31-4c58-9e2a-6f0d81c3e003"), new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, "0 0 3 * * ?", "审计日志清理：每天凌晨 3 点按 AuditLog:RetentionDays 配置分批删除过期审计日志", "审计日志清理", true, "Default", "audit-log-cleanup-job", "Admin.Jobs.AuditLogCleanupJob" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppJobConfigs_JobName",
                table: "AppJobConfigs",
                column: "JobName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppJobLogs_FireInstanceId",
                table: "AppJobLogs",
                column: "FireInstanceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppJobLogs_JobConfigId_StartTime",
                table: "AppJobLogs",
                columns: new[] { "JobConfigId", "StartTime" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppJobLogs");

            migrationBuilder.DropTable(
                name: "AppJobConfigs");
        }
    }
}
