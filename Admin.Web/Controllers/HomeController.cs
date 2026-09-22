using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.UI.Navigation;

namespace Admin.Web.Controllers
{
    /// <summary>
    /// 工作台外壳页：负责组装左侧菜单与（宿主侧的）租户切换器。
    /// </summary>
    [Authorize]
    public class HomeController : AbpController
    {
        private readonly IMenuManager _menuManager;
        private readonly ICurrentTenant _currentTenant;
        private readonly IPermissionChecker _permissionChecker;
        private readonly ITenantAppService _tenantAppService;
        private readonly AbpLocalizationOptions _localizationOptions;

        public HomeController(
            IMenuManager menuManager,
            ICurrentTenant currentTenant,
            IPermissionChecker permissionChecker,
            ITenantAppService tenantAppService,
            IOptions<AbpLocalizationOptions> localizationOptions)
        {
            _menuManager = menuManager;
            _currentTenant = currentTenant;
            _permissionChecker = permissionChecker;
            _tenantAppService = tenantAppService;
            _localizationOptions = localizationOptions.Value;
        }

        public async Task<IActionResult> Index()
        {
            var menu = await _menuManager.GetAsync(StandardMenus.Main);

            var model = new HomeIndexViewModel
            {
                Menu = menu,
                UserName = User.Identity?.Name ?? string.Empty,
                TenantSwitch = await BuildTenantSwitchAsync()
            };

            return View(model);
        }

        public IActionResult Console()
        {
            return View();
        }

        /// <summary>
        /// 语言切换端点（自建）。
        /// </summary>
        /// <remarks>
        /// 验证结论：ABP 内建 <c>/Abp/Languages/Switch</c>（由 Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared
        /// 的 AbpLanguagesController 提供）在本项目程序集集中并未出现（对 10.6.0 的
        /// Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared.dll 做字符串扫描，无任何 Languages/Switch 或
        /// LanguagesController 字面量，且 Admin.Web 未 [DependsOn] 该主题模块），故自建端点。
        /// 写入 ABP/AspNetCore 本地化约定的 Cookie 名 <c>.AspNetCore.Culture</c>（格式
        /// c=&lt;culture&gt;|uic=&lt;culture&gt;），由 UseAbpRequestLocalization 在后续请求中读取。
        ///
        /// 健壮性（对抗性验证发现的缺陷修复）：
        /// 1) <paramref name="culture"/> 是用户可控输入，必须先与 <see cref="AbpLocalizationOptions.Languages"/>
        ///    比对，只接受已登记的语言；否则 <c>new RequestCulture("!!bad!!")</c> 会抛
        ///    CultureNotFoundException → 500（实测过）。
        /// 2) <paramref name="returnUrl"/> 用 <see cref="IUrlHelper.IsLocalUrl"/> 校验，非本地地址一律回首页。
        ///    原先直接用 <c>LocalRedirect</c>，对非本地 URL 会抛异常 → 500（实测过）。虽然「失败关闭」
        ///    不构成开放重定向漏洞，但不应把用户可控输入变成 500。
        /// </remarks>
        [HttpGet("/Home/SetLanguage")]
        [AllowAnonymous]
        public IActionResult SetLanguage(string culture, string returnUrl)
        {
            if (!string.IsNullOrWhiteSpace(culture) && IsRegisteredCulture(culture))
            {
                Response.Cookies.Append(
                    CookieRequestCultureProvider.DefaultCookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture, culture)),
                    new CookieOptions
                    {
                        HttpOnly = false,
                        IsEssential = true,
                        SameSite = SameSiteMode.Lax,
                        Expires = DateTimeOffset.UtcNow.AddYears(1)
                    });
            }

            // 非本地 returnUrl（含 protocol-relative 与绝对外站地址）一律回首页，绝不外跳
            var target = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/";

            return Redirect(target);
        }

        /// <summary>culture 是否为 <see cref="AbpLocalizationOptions.Languages"/> 中已登记的语言（忽略大小写）。</summary>
        private bool IsRegisteredCulture(string culture)
        {
            return _localizationOptions.Languages.Any(
                l => string.Equals(l.CultureName, culture, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 通用错误页（自包含 layui 页面，见 Views/Shared/Error.cshtml）。
        /// [AllowAnonymous]：类级 [Authorize] 会让未登录/会话已失效用户访问本页时被弹回登录页，
        /// 错误提示反而看不到。本页只暴露 RequestId、不含异常细节，可安全匿名访问。
        /// </summary>
        [AllowAnonymous]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        /// <summary>
        /// 组装租户切换器：仅宿主侧且具备 TenantManagementPermissions.Tenants.Default 才渲染。
        /// 租户列表复用 ITenantAppService（其内部同样校验该权限），避免旁路数据来源。
        /// </summary>
        private async Task<TenantSwitchViewModel> BuildTenantSwitchAsync()
        {
            var model = new TenantSwitchViewModel
            {
                CurrentTenantName = _currentTenant.Name
            };

            // 切换器只面向宿主侧管理员：租户上下文里不显示，避免租户管理员互相越界
            if (_currentTenant.Id != null)
            {
                return model;
            }

            var canSwitch = await _permissionChecker.IsGrantedAsync(TenantManagementPermissions.Tenants.Default);

            if (!canSwitch)
            {
                return model;
            }

            try
            {
                var tenants = await _tenantAppService.GetListAsync(new GetTenantsInput
                {
                    MaxResultCount = 100,
                    Sorting = nameof(TenantDto.Name)
                });

                model.CanSwitch = true;
                model.Tenants = tenants.Items
                    .Select(t => new TenantSwitchItemDto { Id = t.Id, Name = t.Name ?? string.Empty })
                    .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex)
            {
                // 列表拉取失败时降级为「不渲染切换器」，不影响外壳页本身
                Logger.LogWarning(ex, "加载租户列表失败，本次不渲染租户切换器。");
            }

            return model;
        }
    }
}
