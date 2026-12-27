using Admin.Permissions;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 声明类型管理（管理线）。
/// 社区版不含 IIdentityClaimTypeAppService（Pro 能力），按架构裁决走「自研薄层 + 仓储直调」：
/// IdentityClaimTypeManager 负责业务校验（名称唯一、静态声明禁改名/禁删），
/// IIdentityClaimTypeRepository 负责持久化。
/// 鉴权：使用平台自定义的 Admin.ClaimTypes 及其按钮级子权限。
/// </summary>
[Area("Admin")]
[Authorize(AdminPermissions.ClaimTypes)]
public class ClaimTypesController : AbpController
{
    private readonly IIdentityClaimTypeRepository _claimTypeRepository;
    private readonly IdentityClaimTypeManager _claimTypeManager;
    private readonly IPermissionChecker _permissionChecker;

    public ClaimTypesController(
        IIdentityClaimTypeRepository claimTypeRepository,
        IdentityClaimTypeManager claimTypeManager,
        IPermissionChecker permissionChecker)
    {
        _claimTypeRepository = claimTypeRepository;
        _claimTypeManager = claimTypeManager;
        _permissionChecker = permissionChecker;
    }

    /// <summary>声明类型列表页。</summary>
    public async Task<IActionResult> Index()
    {
        return View(new ClaimTypeIndexViewModel
        {
            CanCreate = await _permissionChecker.IsGrantedAsync(AdminPermissions.ClaimTypeActions.Create),
            CanUpdate = await _permissionChecker.IsGrantedAsync(AdminPermissions.ClaimTypeActions.Update),
            CanDelete = await _permissionChecker.IsGrantedAsync(AdminPermissions.ClaimTypeActions.Delete)
        });
    }

    /// <summary>分页查询（layui table 数据源）。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetList(ClaimTypeQueryInput input)
    {
        var filter = Normalize(input.Filter);
        var skipCount = (Math.Max(input.Page, 1) - 1) * input.Limit;

        var items = await _claimTypeRepository.GetListAsync(
            sorting: "Name",
            maxResultCount: input.Limit,
            skipCount: skipCount,
            filter: filter);

        var totalCount = await _claimTypeRepository.GetCountAsync(filter);

        var rows = items.Select(x => new ClaimTypeListDto
        {
            Id = x.Id,
            Name = x.Name,
            Required = x.Required,
            IsStatic = x.IsStatic,
            ValueType = x.ValueType.ToString(),
            Description = x.Description
        }).ToList();

        return LayuiResult.OkTable(totalCount, rows);
    }

    /// <summary>新增声明类型表单页。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.ClaimTypeActions.Create)]
    public IActionResult Create()
    {
        return View(new ClaimTypeFormDto());
    }

    /// <summary>编辑声明类型表单页。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.ClaimTypeActions.Update)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var claimType = await _claimTypeRepository.GetAsync(id);

        return View(new ClaimTypeFormDto
        {
            Id = claimType.Id,
            Name = claimType.Name,
            Required = claimType.Required,
            IsStatic = claimType.IsStatic,
            ValueType = claimType.ValueType.ToString(),
            Regex = claimType.Regex,
            RegexDescription = claimType.RegexDescription,
            Description = claimType.Description,
            ConcurrencyStamp = claimType.ConcurrencyStamp ?? string.Empty
        });
    }

    /// <summary>新增声明类型。</summary>
    [HttpPost]
    [UnitOfWork]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.ClaimTypeActions.Create)]
    public async Task<LayuiResult> Create(ClaimTypeSaveInput input)
    {
        var name = Normalize(input.Name);

        if (string.IsNullOrWhiteSpace(name))
        {
            return LayuiResult.Error("请填写声明名称");
        }

        var claimType = new IdentityClaimType(
            GuidGenerator.Create(),
            name!,
            required: input.Required,
            isStatic: false,
            regex: Normalize(input.Regex),
            regexDescription: Normalize(input.RegexDescription),
            description: Normalize(input.Description),
            valueType: ParseValueType(input.ValueType));

        // manager 先做名称唯一等业务校验，仓储再持久化
        await _claimTypeManager.CreateAsync(claimType);
        await _claimTypeRepository.InsertAsync(claimType, autoSave: true);

        return LayuiResult.Ok("声明类型已创建");
    }

    /// <summary>更新声明类型（名称与静态标记不可改）。</summary>
    [HttpPost]
    [UnitOfWork]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.ClaimTypeActions.Update)]
    public async Task<LayuiResult> Update(ClaimTypeSaveInput input)
    {
        if (!input.Id.HasValue)
        {
            return LayuiResult.Error("缺少声明类型 Id");
        }

        var claimType = await _claimTypeRepository.GetAsync(input.Id.Value);

        claimType.Description = Normalize(input.Description);
        claimType.Required = input.Required;
        claimType.Regex = Normalize(input.Regex);
        claimType.RegexDescription = Normalize(input.RegexDescription);
        claimType.ValueType = ParseValueType(input.ValueType);
        claimType.ConcurrencyStamp = input.ConcurrencyStamp;

        await _claimTypeManager.UpdateAsync(claimType);

        return LayuiResult.Ok("声明类型已更新");
    }

    /// <summary>删除声明类型（静态/内置声明由 manager 校验拒绝）。</summary>
    [HttpPost]
    [UnitOfWork]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.ClaimTypeActions.Delete)]
    public async Task<LayuiResult> Delete(Guid id)
    {
        var claimType = await _claimTypeRepository.GetAsync(id);

        if (claimType.IsStatic)
        {
            return LayuiResult.Error("内置声明类型不可删除");
        }

        await _claimTypeManager.DeleteAsync(id);
        await _claimTypeRepository.DeleteAsync(claimType, autoSave: true);

        return LayuiResult.Ok("声明类型已删除");
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>值类型解析：无法识别时回退 String（IdentityClaimValueType 默认值）。</summary>
    private static IdentityClaimValueType ParseValueType(string? value)
    {
        return Enum.TryParse<IdentityClaimValueType>(value, ignoreCase: true, out var parsed)
            ? parsed
            : IdentityClaimValueType.String;
    }
}
