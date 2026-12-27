using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 租户管理。
/// 列表页列出全部租户（仅主机侧可见）；新增 / 编辑以 iframe 弹层完成。
/// 每个租户可配置独立的默认数据库连接串：列表只展示「是否已配置」，
/// 真实连接串（含敏感信息）只在详情页按 <c>Tenants.ManageConnectionStrings</c> 权限回显。
/// 读写的落地实现是 ABP 的 <see cref="ITenantAppService"/>，
/// 因此连接串的隔离语义与运行期多租户库切换同源。
/// </summary>
[Area("Admin")]
[Authorize(TenantManagementPermissions.Tenants.Default)]
public class TenantsController : AbpController
{
    private readonly ITenantAppService _tenantAppService;
    private readonly IPermissionChecker _permissionChecker;
    private readonly ITenantStore _tenantStore;
    private readonly ILogger<TenantsController> _logger;
    private readonly string _tenantCookieName;

    public TenantsController(
        ITenantAppService tenantAppService,
        IPermissionChecker permissionChecker,
        ITenantStore tenantStore,
        ILogger<TenantsController> logger,
        IOptions<AbpAspNetCoreMultiTenancyOptions> multiTenancyOptions)
    {
        _tenantAppService = tenantAppService;
        _permissionChecker = permissionChecker;
        _tenantStore = tenantStore;
        _logger = logger;
        _tenantCookieName = multiTenancyOptions.Value.TenantKey;
    }

    /// <summary>租户管理列表页。</summary>
    public async Task<IActionResult> Index()
    {
        var model = new TenantIndexViewModel
        {
            CanCreate = await _permissionChecker.IsGrantedAsync(TenantManagementPermissions.Tenants.Create),
            CanUpdate = await _permissionChecker.IsGrantedAsync(TenantManagementPermissions.Tenants.Update),
            CanDelete = await _permissionChecker.IsGrantedAsync(TenantManagementPermissions.Tenants.Delete),
            CanManageConnectionString = await _permissionChecker.IsGrantedAsync(TenantManagementPermissions.Tenants.ManageConnectionStrings),
        };

        return View(model);
    }

    /// <summary>分页查询租户列表（layui table 数据源）。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetList(TenantListQueryInput input)
    {
        var result = await _tenantAppService.GetListAsync(new GetTenantsInput
        {
            Filter = input.Filter,
            Sorting = BuildSorting(input.Field, input.Order),
            SkipCount = (Math.Max(input.Page, 1) - 1) * input.Limit,
            MaxResultCount = input.Limit
        });

        // 列表以「是否有独立连接串」的布尔态替代真实连接串（敏感信息只在详情页回显）
        var rows = new List<object>(result.Items.Count);

        foreach (var tenant in result.Items)
        {
            var connectionString = await TryGetConnectionStringAsync(tenant.Id);

            rows.Add(new
            {
                tenant.Id,
                tenant.Name,
                HasConnectionString = !string.IsNullOrWhiteSpace(connectionString),
                tenant.ConcurrencyStamp
            });
        }

        return LayuiResult.OkTable(result.TotalCount, rows);
    }

    /// <summary>新增租户表单页。</summary>
    [HttpGet]
    [Authorize(TenantManagementPermissions.Tenants.Create)]
    public IActionResult Create()
    {
        return View(new TenantFormDto());
    }

    /// <summary>编辑租户表单页。</summary>
    [HttpGet]
    [Authorize(TenantManagementPermissions.Tenants.Update)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var tenant = await _tenantAppService.GetAsync(id);

        var model = new TenantFormDto
        {
            Id = tenant.Id,
            Name = tenant.Name ?? string.Empty,
            ConcurrencyStamp = tenant.ConcurrencyStamp
        };

        return View(model);
    }

    /// <summary>租户详情（只读弹层）；连接串按权限决定是否回显。</summary>
    [HttpGet]
    public async Task<IActionResult> Detail(Guid id)
    {
        var tenant = await _tenantAppService.GetAsync(id);

        var canManageConnectionString = await _permissionChecker
            .IsGrantedAsync(TenantManagementPermissions.Tenants.ManageConnectionStrings);

        var connectionString = canManageConnectionString
            ? await TryGetConnectionStringAsync(id)
            : null;

        var model = new TenantDetailDto
        {
            Id = tenant.Id,
            Name = tenant.Name ?? string.Empty,
            HasConnectionString = !string.IsNullOrWhiteSpace(connectionString),
            ConnectionString = connectionString,
            ConcurrencyStamp = tenant.ConcurrencyStamp
        };

        return View(model);
    }

    /// <summary>新增租户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(TenantManagementPermissions.Tenants.Create)]
    public async Task<LayuiResult> Create(TenantSaveInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            return LayuiResult.Error("请填写租户名称");
        }

        await _tenantAppService.CreateAsync(new TenantCreateDto
        {
            Name = input.Name.Trim(),
            // 新建租户默认使用与主机相同的管理员账号 / 口令，便于首次进入后台
            AdminEmailAddress = "admin@abp.io",
            AdminPassword = "1q2w3E*"
        });

        return LayuiResult.Ok("新增租户成功");
    }

    /// <summary>更新租户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(TenantManagementPermissions.Tenants.Update)]
    public async Task<LayuiResult> Update(TenantSaveInput input)
    {
        if (!input.Id.HasValue)
        {
            return LayuiResult.Error("缺少租户 Id");
        }

        if (string.IsNullOrWhiteSpace(input.Name))
        {
            return LayuiResult.Error("请填写租户名称");
        }

        // ABP 的更新 DTO 不带 ConcurrencyStamp，这里按 Id 重新取一份当前值，
        // 保证服务端乐观并发校验始终基于最新快照。
        var current = await _tenantAppService.GetAsync(input.Id.Value);

        await _tenantAppService.UpdateAsync(input.Id.Value, new TenantUpdateDto
        {
            Name = input.Name.Trim(),
            ConcurrencyStamp = current.ConcurrencyStamp
        });

        return LayuiResult.Ok("更新租户成功");
    }

    /// <summary>删除租户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(TenantManagementPermissions.Tenants.Delete)]
    public async Task<LayuiResult> Delete(Guid id)
    {
        if (id == Guid.Empty)
        {
            return LayuiResult.Error("缺少租户 Id");
        }

        await _tenantAppService.DeleteAsync(id);

        return LayuiResult.Ok("删除租户成功");
    }

    /// <summary>连接串配置表单页（iframe 弹层专用）；回显当前默认连接串。</summary>
    [HttpGet]
    [Authorize(TenantManagementPermissions.Tenants.ManageConnectionStrings)]
    public async Task<IActionResult> ConnectionString(Guid id)
    {
        var tenant = await _tenantAppService.GetAsync(id);

        var model = new TenantConnectionStringFormDto
        {
            Id = tenant.Id,
            Name = tenant.Name ?? string.Empty,
            ConnectionString = await TryGetConnectionStringAsync(id)
        };

        return View("ConnectionString", model);
    }

    /// <summary>保存租户的默认数据库连接串（覆盖式；留空表示清除独立连接串）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(TenantManagementPermissions.Tenants.ManageConnectionStrings)]
    public async Task<LayuiResult> SaveConnectionString(TenantConnectionStringSaveInput input)
    {
        if (input.Id == Guid.Empty)
        {
            return LayuiResult.Error("缺少租户 Id");
        }

        var connectionString = input.ConnectionString?.Trim();

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            await _tenantAppService.DeleteDefaultConnectionStringAsync(input.Id);
            return LayuiResult.Ok("已清除独立连接串，该租户将回退到共享数据库");
        }

        await _tenantAppService.UpdateDefaultConnectionStringAsync(input.Id, connectionString);
        return LayuiResult.Ok("连接串已保存，该租户下次请求即使用独立数据库");
    }

    /// <summary>
    /// 切换当前会话的租户上下文（写 <c>__tenant</c> cookie）。
    /// 仅宿主侧且具备 <see cref="TenantManagementPermissions.Tenants.Default"/> 的管理员可用；
    /// 传空租户名表示切回宿主。切换成功后需重新登录（跳转注销）以重建租户上下文里的会话。
    /// </summary>
    [HttpPost]
    [Authorize(TenantManagementPermissions.Tenants.Default)]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> Switch(string? name)
    {
        var tenantName = name?.Trim();

        if (!string.IsNullOrEmpty(tenantName))
        {
            // 服务端校验目标租户存在，避免把无效租户名写进 cookie 造成后续请求 404
            var tenant = await _tenantStore.FindAsync(tenantName);

            if (tenant == null)
            {
                return LayuiResult.Error($"租户 {tenantName} 不存在");
            }

            Response.Cookies.Append(
                _tenantCookieName,
                tenant.Name ?? tenantName,
                new CookieOptions
                {
                    Path = "/",
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Lax
                });

            return LayuiResult.Ok($"已切换到租户 {tenant.Name ?? tenantName}，请重新登录");
        }

        // 切回宿主：移除租户 cookie
        Response.Cookies.Delete(
            _tenantCookieName,
            new CookieOptions { Path = "/" });

        return LayuiResult.Ok("已切回宿主，请重新登录");
    }

    /// <summary>
    /// 读取租户的默认连接串；调用方无租户管理权限或读取失败时返回 null（按「未配置」展示）。
    /// </summary>
    private async Task<string?> TryGetConnectionStringAsync(Guid id)
    {
        try
        {
            return await _tenantAppService.GetDefaultConnectionStringAsync(id);
        }
        catch (Volo.Abp.Authorization.AbpAuthorizationException)
        {
            // 当前账号无权查看连接串——静默按未配置处理，避免把权限细节暴露到列表
            _logger.LogDebug("无权限读取租户 {TenantId} 的连接串，按未配置展示。", id);
            return null;
        }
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
