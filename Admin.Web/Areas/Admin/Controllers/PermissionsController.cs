using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Admin.Permissions;
using Admin.Web.Models;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 权限配置。
/// 角色管理 / 用户管理的行内「权限」按钮都以 iframe 弹层直接打开本页的权限树，
/// 弹层的「保存 / 取消」由各自的列表页配置。
/// 读写的落地实现是 ABP 的 <see cref="IPermissionAppService"/>，因此授权结果与运行期的权限校验同源。
/// </summary>
[Area("Admin")]
[Authorize]
public class PermissionsController : AdminAreaController
{
    private readonly IPermissionAppService _permissionAppService;
    private readonly IPermissionChecker _permissionChecker;

    public PermissionsController(
        IPermissionAppService permissionAppService,
        IPermissionChecker permissionChecker,
        ILoggerFactory loggerFactory)
        : base(loggerFactory)
    {
        _permissionAppService = permissionAppService;
        _permissionChecker = permissionChecker;
    }

    /// <summary>
    /// 权限配置页（权限树，以 iframe 弹层打开）。
    /// 用户主体的 providerKey 是用户 Id，ABP 返回的 EntityDisplayName 不一定可读，
    /// 因此列表页可通过 displayName 传入用户名 / 角色名用于标题展示。
    /// </summary>
    [HttpGet]
    public Task<IActionResult> Configure(string providerName, string providerKey, string? displayName = null)
    {
        return ExecuteViewAsync(async () =>
        {
            var provider = NormalizeProvider(providerName);

            if (string.IsNullOrWhiteSpace(providerKey))
            {
                return View("ErrorPage", "缺少权限主体标识");
            }

            // 列表页只给有权限的账号显示入口，这里再兜一层，防住直接拼 URL 访问
            if (!await CanConfigureAsync(provider))
            {
                return View("ErrorPage", "您没有配置该权限的权限");
            }

            var permissions = await _permissionAppService.GetAsync(provider, providerKey);

            var groups = permissions.Groups.Select(x => BuildGroupNode(x, provider, providerKey)).ToList();
            var rows = BuildRows(groups);

            var model = new PermissionConfigureViewModel
            {
                ProviderName = provider,
                ProviderKey = providerKey,
                DisplayName = !string.IsNullOrWhiteSpace(displayName)
                    ? displayName!
                    : permissions.EntityDisplayName ?? providerKey,
                PermissionCount = rows.Count(x => !x.IsGroup),
                InheritedCount = rows.Count(x => !x.IsGroup && x.IsInherited),
                SubmittableCount = rows.Count(x => !x.IsGroup && x.Index >= 0),
                Rows = rows
            };

            return View(model);
        });
    }

    /// <summary>保存权限配置（覆盖式：未勾选的权限会以 false 提交并回收）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Update(PermissionUpdateInput input)
    {
        return ExecuteAsync(async () =>
        {
            var provider = NormalizeProvider(input.ProviderName);

            if (string.IsNullOrWhiteSpace(input.ProviderKey))
            {
                return LayuiResult.Error("缺少权限主体标识");
            }

            if (!await CanConfigureAsync(provider))
            {
                return LayuiResult.Error("您没有配置该权限的权限", 403);
            }

            if (input.Permissions.Count == 0)
            {
                // 主体没有任何「可自行管理」的权限项（例如权限全部来自所属角色），
                // 此时无内容可写，按成功处理避免前端报错。
                return LayuiResult.Ok("没有需要变更的权限");
            }

            await _permissionAppService.UpdateAsync(provider, input.ProviderKey, new UpdatePermissionsDto
            {
                Permissions = input.Permissions
                    .Where(x => !string.IsNullOrWhiteSpace(x.Name))
                    .Select(x => new UpdatePermissionDto
                    {
                        Name = x.Name.Trim(),
                        IsGranted = x.IsGranted
                    })
                    .ToArray()
            });

            return LayuiResult.Ok("权限已保存，相关用户下次请求即生效");
        });
    }

    /// <summary>
    /// 把权限树按展示顺序平铺，并给每个权限项分配提交下标。
    /// 分组标题行只占位展示（Index = -1），权限项从 0 开始连续编号，
    /// 视图据此渲染 Permissions[下标].Name / .IsGranted，服务端即可绑定成完整列表。
    /// </summary>
    private static List<PermissionRowViewModel> BuildRows(List<PermissionNodeViewModel> groups)
    {
        var rows = new List<PermissionRowViewModel>();
        var nextIndex = 0;

        foreach (var group in groups)
        {
            rows.Add(new PermissionRowViewModel
            {
                Depth = 0,
                DisplayName = group.DisplayName,
                IsGranted = group.IsGranted,
                // 分组标题的全选态只看「本主体能管」的权限，继承来的不算
                IsGroupFullyGranted = group.Children.Count > 0
                    && group.Children.All(x => x.IsInherited || x.IsGranted),
                Index = -1
            });

            Append(rows, group.Children, 1, ref nextIndex);
        }

        return rows;
    }

    private static void Append(
        List<PermissionRowViewModel> rows,
        IEnumerable<PermissionNodeViewModel> nodes,
        int depth,
        ref int nextIndex)
    {
        foreach (var node in nodes)
        {
            // 只有「本主体可显式授予、且当前账号有权管理」的权限才参与提交，
            // 下标从 0 连续编号，保证能被绑定回 List<UpdatePermissionDto>。
            var submittable = node.IsEditable && !node.IsInherited;

            rows.Add(new PermissionRowViewModel
            {
                Depth = depth,
                Name = node.Name,
                DisplayName = node.DisplayName,
                IsGranted = node.IsGranted,
                IsEditable = node.IsEditable,
                IsInherited = node.IsInherited,
                GrantedBy = node.GrantedBy,
                Index = submittable ? nextIndex++ : -1
            });

            Append(rows, node.Children, depth + 1, ref nextIndex);
        }
    }

    /// <summary>把 ABP 返回的扁平权限列表按 ParentName 组装成树。</summary>
    private static PermissionNodeViewModel BuildGroupNode(
        PermissionGroupDto group,
        string providerName,
        string providerKey)
    {
        var names = group.Permissions.Select(x => x.Name).ToHashSet(StringComparer.Ordinal);

        var roots = group.Permissions
            .Where(x => x.ParentName is null || !names.Contains(x.ParentName))
            .Select(x => BuildPermissionNode(x, group.Permissions, providerName, providerKey))
            .ToList();

        return new PermissionNodeViewModel
        {
            // 分组节点只用于展示，名称带前缀避免与真实权限名冲突（提交时会被忽略）
            Name = "group:" + group.Name,
            DisplayName = group.DisplayName ?? group.Name,
            IsGranted = roots.Count > 0 && roots.All(x => x.IsGranted),
            IsEditable = roots.Any(x => x.IsEditable),
            Children = roots
        };
    }

    private static PermissionNodeViewModel BuildPermissionNode(
        PermissionGrantInfoDto permission,
        List<PermissionGrantInfoDto> all,
        string providerName,
        string providerKey)
    {
        var children = all
            .Where(x => string.Equals(x.ParentName, permission.Name, StringComparison.Ordinal))
            .Select(x => BuildPermissionNode(x, all, providerName, providerKey))
            .ToList();

        // 自己显式授权的提供程序（其它提供程序带来的都是继承）
        var ownGrant = permission.GrantedProviders
            .Where(x => string.Equals(x.ProviderName, providerName, StringComparison.OrdinalIgnoreCase)
                     && string.Equals(x.ProviderKey, providerKey, StringComparison.Ordinal))
            .ToList();

        var inheritedProviders = permission.GrantedProviders
            .Where(x => !string.Equals(x.ProviderName, providerName, StringComparison.OrdinalIgnoreCase)
                     || !string.Equals(x.ProviderKey, providerKey, StringComparison.Ordinal))
            .ToList();

        return new PermissionNodeViewModel
        {
            Name = permission.Name,
            DisplayName = permission.DisplayName ?? permission.Name,
            IsGranted = permission.IsGranted,
            IsEditable = permission.IsEditable,
            // 已授权、但不是本主体给的 → 继承而来，本主体无法回收
            IsInherited = permission.IsGranted && ownGrant.Count == 0 && inheritedProviders.Count > 0,
            GrantedBy = FormatProviders(inheritedProviders),
            Children = children
        };
    }

    /// <summary>把授权来源格式化成「角色 admin、用户 testuser」这样的可读文本。</summary>
    private static string FormatProviders(IEnumerable<ProviderInfoDto> providers) =>
        string.Join("、", providers
            .Select(x => x.ProviderName switch
            {
                PermissionProviders.Role => $"角色 {x.ProviderKey}",
                PermissionProviders.User => $"用户 {x.ProviderKey}",
                _ => $"{x.ProviderName} {x.ProviderKey}"
            })
            .Distinct());

    private static string NormalizeProvider(string? providerName) =>
        PermissionProviders.IsSupported(providerName) ? providerName! : PermissionProviders.Role;

    /// <summary>配置权限要过 ABP 的 provider 策略（角色 / 用户各自的 ManagePermissions）</summary>
    private async Task<bool> CanConfigureAsync(string providerName)
    {
        var permission = PermissionProviders.Role.Equals(providerName, StringComparison.OrdinalIgnoreCase)
            ? IdentityPermissions.Roles.ManagePermissions
            : IdentityPermissions.Users.ManagePermissions;

        return await _permissionChecker.IsGrantedAsync(permission);
    }
}
