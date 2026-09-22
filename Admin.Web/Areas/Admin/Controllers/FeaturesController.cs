using Admin.Localization;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Features;
using Volo.Abp.TenantManagement;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 功能管理页（列表 + iframe 弹层标准范式）。
///
/// 鉴权（设计 §1.1 结论 1，C-1 冻结）：整页/接口统一 <see cref="FeatureManagementPermissions.ManageHostFeatures"/>
/// （ABP 10.6 无 ManageTenantFeatures 常量，租户级授权同样由该权限与 provider-policy 框架校验把关），
/// 零新增权限定义。
///
/// 读写主口径（D6/Q4）：IFeatureAppService.GetAsync("T", tenantId) 读 + UpdateAsync("T", tenantId, dto) 写；
/// 列表数据源复用上期 ITenantAppService.GetListAsync；"已开通功能数"列按 U4 降级显示"—"（避免 N+1）。
/// </summary>
[Area("Admin")]
[Authorize(FeatureManagementPermissions.ManageHostFeatures)]
public class FeaturesController : AdminAreaController
{
    private readonly IFeatureAppService _featureAppService;
    private readonly ITenantAppService _tenantAppService;
    private readonly IStringLocalizer<AdminResource> _localizer;

    public FeaturesController(
        IFeatureAppService featureAppService,
        ITenantAppService tenantAppService,
        IStringLocalizer<AdminResource> localizer,
        ILoggerFactory loggerFactory)
        : base(loggerFactory)
    {
        _featureAppService = featureAppService;
        _tenantAppService = tenantAppService;
        _localizer = localizer;
    }

    /// <summary>功能管理列表页。</summary>
    public IActionResult Index()
    {
        return View(new FeatureIndexViewModel { CanManage = true });
    }

    /// <summary>分页查询租户列表（layui table 数据源，复用上期租户数据源）。</summary>
    [HttpGet]
    public Task<IActionResult> GetList(TenantListQueryInput input)
    {
        return ExecuteAsync(async () =>
        {
            var result = await _tenantAppService.GetListAsync(new GetTenantsInput
            {
                Filter = input.Filter,
                Sorting = BuildSorting(input.Field, input.Order),
                SkipCount = (Math.Max(input.Page, 1) - 1) * input.Limit,
                MaxResultCount = input.Limit
            });

            // U4：IFeatureAppService 无批量统计接口，为避免 N+1，"已开通功能数"列降级显示"—"，
            // 真实开关状态在弹层内可见
            var rows = result.Items.Select(tenant => new
            {
                tenant.Id,
                tenant.Name
            }).ToList();

            return LayuiResult.OkTable(result.TotalCount, rows);
        });
    }

    /// <summary>功能授权表单页（iframe 弹层专用；子页无保存按钮，按钮条由列表页配置）。</summary>
    [HttpGet]
    public Task<IActionResult> Grant(Guid id)
    {
        return ExecuteViewAsync(async () =>
        {
            var tenant = await _tenantAppService.GetAsync(id);

            // 租户级授权：providerName="T" + providerKey=tenantId
            var features = await _featureAppService.GetAsync(
                TenantFeatureValueProvider.ProviderName,
                id.ToString());

            var model = new FeatureGrantViewModel
            {
                TenantId = tenant.Id,
                TenantName = tenant.Name ?? string.Empty,
                Groups = features.Groups.ToList()
            };

            return View("GrantForm", model);
        });
    }

    /// <summary>保存租户级功能授权。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> SaveGrant(FeatureGrantSaveInput input)
    {
        return ExecuteAsync(async () =>
        {
            if (input.TenantId == Guid.Empty)
            {
                return LayuiResult.Error(_localizer["Features:TenantIdRequired"].Value);
            }

            // bool 开关映射为 Feature 值 "true"/"false"（UpdateFeatureDto.Value）
            var dto = new UpdateFeaturesDto
            {
                Features = input.Features
                    .Where(f => !string.IsNullOrWhiteSpace(f.Name))
                    .Select(f => new UpdateFeatureDto
                    {
                        Name = f.Name,
                        Value = f.IsSelected ? "true" : "false"
                    })
                    .ToList()
            };

            await _featureAppService.UpdateAsync(
                TenantFeatureValueProvider.ProviderName,
                input.TenantId.ToString(),
                dto);

            return LayuiResult.Ok(_localizer["Features:Saved"].Value);
        });
    }

    private static readonly Dictionary<string, string> SortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = "Name",
        ["creationTime"] = "CreationTime",
    };

    private static string? BuildSorting(string? field, string? order)
    {
        if (string.IsNullOrWhiteSpace(field) || !SortFields.TryGetValue(field, out var column))
        {
            return null;
        }

        var direction = string.Equals(order, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";
        return $"{column} {direction}";
    }
}
