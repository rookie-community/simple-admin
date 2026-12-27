using Admin.EntityFrameworkCore;
using Admin.Localization;
using Admin.MultiTenancy;
using Admin.Web.Filters;
using Admin.Web.HealthChecks;
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.MicrosoftAccount;
using Admin.Web.Identity;
using Admin.Web.Menus;
using Admin.Web.Theming;
using Microsoft.AspNetCore.Extensions.DependencyInjection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation.AspNetCore;
using Volo.Abp;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.Libs;
using Volo.Abp.AspNetCore.Mvc.Localization;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared;
using Volo.Abp.AspNetCore.Mvc.UI.Theming;
using Volo.Abp.AspNetCore.Serilog;
using Volo.Abp.AspNetCore.SignalR;
using Volo.Abp.Auditing;
using Volo.Abp.Autofac;
using Volo.Abp.Identity.AspNetCore;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.OpenIddict;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Volo.Abp.Swashbuckle;
using Volo.Abp.UI.Navigation;
using Volo.Abp.UI.Navigation.Urls;
using Volo.Abp.VirtualFileSystem;

namespace Admin.Web
{
    [DependsOn(
        typeof(AdminHttpApiModule),
        typeof(AdminApplicationModule),
        typeof(AdminEntityFrameworkCoreModule),
        //typeof(AdminMongoDbModule),
        typeof(AbpAutofacModule),
        typeof(AbpIdentityAspNetCoreModule),
        typeof(AbpOpenIddictAspNetCoreModule),
        typeof(AbpSwashbuckleModule),
        typeof(AbpAspNetCoreSerilogModule),
        typeof(AbpAspNetCoreSignalRModule)
    )]
    public class AdminWebModule : AbpModule
    {
        public override void PreConfigureServices(ServiceConfigurationContext context)
        {
            var hostingEnvironment = context.Services.GetHostingEnvironment();
            var configuration = context.Services.GetConfiguration();

            context.Services.PreConfigure<AbpMvcDataAnnotationsLocalizationOptions>(options =>
            {
                options.AddAssemblyResource(
                    typeof(AdminResource),
                    typeof(AdminDomainModule).Assembly,
                    typeof(AdminDomainSharedModule).Assembly,
                    typeof(AdminApplicationModule).Assembly,
                    typeof(AdminApplicationContractsModule).Assembly,
                    typeof(AdminWebModule).Assembly
                );
            });

            PreConfigure<OpenIddictBuilder>(builder =>
            {
                builder.AddValidation(options =>
                {
                    options.AddAudiences("Admin");
                    options.UseLocalServer();
                    options.UseAspNetCore();
                });
            });

            if (!hostingEnvironment.IsDevelopment())
            {
                PreConfigure<AbpOpenIddictAspNetCoreOptions>(options =>
                {
                    options.AddDevelopmentEncryptionAndSigningCertificate = false;
                });

                PreConfigure<OpenIddictServerBuilder>(serverBuilder =>
                {
                    serverBuilder.AddProductionEncryptionAndSigningCertificate("openiddict.pfx", configuration["AuthServer:CertificatePassPhrase"]!);
                    serverBuilder.SetIssuer(new Uri(configuration["AuthServer:Authority"]!));
                });
            }
        }

        public override void ConfigureServices(ServiceConfigurationContext context)
        {
            var hostingEnvironment = context.Services.GetHostingEnvironment();
            var configuration = context.Services.GetConfiguration();

            if (!configuration.GetValue<bool>("App:DisablePII"))
            {
                Microsoft.IdentityModel.Logging.IdentityModelEventSource.ShowPII = true;
                Microsoft.IdentityModel.Logging.IdentityModelEventSource.LogCompleteSecurityArtifact = true;
            }

            if (!configuration.GetValue<bool>("AuthServer:RequireHttpsMetadata"))
            {
                Configure<OpenIddictServerAspNetCoreOptions>(options =>
                {
                    options.DisableTransportSecurityRequirement = true;
                });

                Configure<ForwardedHeadersOptions>(options =>
                {
                    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
                    options.KnownIPNetworks.Clear();
                    options.KnownProxies.Clear();
                });
            }

            if (hostingEnvironment.IsDevelopment())
            {
                context.Services.AddRazorPages()
                    .AddRazorRuntimeCompilation();
            }

            // 全局异常过滤器：仅处理 Admin 区域控制器（过滤器内部按 area 过滤），
            // 追加在 ABP 全局过滤器之后，保证登记顺序上最靠近 Action。
            Configure<MvcOptions>(options =>
            {
                options.Filters.Add<AdminExceptionFilter>();
            });

            ConfigureUrls(configuration);
            ConfigureHealthChecks(context);
            ConfigureAuthentication(context);
            ConfigureExternalProviders(context, configuration);
            ConfigureAuditing();
            ConfigureTenantResolution();
            ConfigureVirtualFileSystem(hostingEnvironment);
            ConfigureAutoApiControllers();
            ConfigureSwaggerServices(context.Services);

            Configure<PermissionManagementOptions>(options =>
            {
                options.IsDynamicPermissionStoreEnabled = true;
            });

            // 注册 ABP 菜单贡献者：layuiadmin 外壳页的左侧菜单由它驱动
            Configure<AbpNavigationOptions>(options =>
            {
                options.MenuContributors.Add(new AdminMainMenuContributor());
            });

            Configure<AbpMvcLibsOptions>(options =>
            {
                options.CheckLibs = false;
            });

            Configure<AbpThemingOptions>(options =>
            {
                // 仅设置 DefaultThemeName 无效：异常来自"未注册任何主题"的检查。
                // ABP 内建视图（OpenIddict 授权页等）会通过 IThemeManager 取布局，必须注册一个主题。
                options.Themes.Add<LayuiTheme>();
                options.DefaultThemeName = LayuiTheme.Name;
            });
        }

        private void ConfigureHealthChecks(ServiceConfigurationContext context)
        {
            context.Services.AddAbpSolution1HealthChecks();
        }

        private void ConfigureUrls(IConfiguration configuration)
        {
            Configure<AppUrlOptions>(options =>
            {
                options.Applications["MVC"].RootUrl = configuration["App:SelfUrl"];
            });
        }

        private void ConfigureExternalProviders(ServiceConfigurationContext context, IConfiguration configuration)
        {
            // 第三方登录：按配置动态注册（默认全部关闭，填写 ClientId/ClientSecret 并 Enabled=true 后生效）
            context.Services.Configure<ExternalProvidersOptions>(configuration.GetSection("ExternalProviders"));

            var options = configuration.GetSection("ExternalProviders").Get<ExternalProvidersOptions>() ?? new ExternalProvidersOptions();
            var enabledProviders = options.GetEnabledProviders().ToList();
            if (enabledProviders.Count == 0)
            {
                return;
            }

            var authenticationBuilder = context.Services.AddAuthentication();
            foreach (var provider in enabledProviders)
            {
                switch (ExternalProvidersOptions.NormalizeName(provider.Name))
                {
                    case "Google":
                        authenticationBuilder.AddGoogle(o =>
                        {
                            o.ClientId = provider.ClientId;
                            o.ClientSecret = provider.ClientSecret;
                            o.SignInScheme = Microsoft.AspNetCore.Identity.IdentityConstants.ExternalScheme;
                        });
                        break;
                    case "Microsoft":
                        authenticationBuilder.AddMicrosoftAccount(o =>
                        {
                            o.ClientId = provider.ClientId;
                            o.ClientSecret = provider.ClientSecret;
                            o.SignInScheme = Microsoft.AspNetCore.Identity.IdentityConstants.ExternalScheme;
                        });
                        break;
                    case "Facebook":
                        authenticationBuilder.AddFacebook(o =>
                        {
                            o.AppId = provider.ClientId;
                            o.AppSecret = provider.ClientSecret;
                            o.SignInScheme = Microsoft.AspNetCore.Identity.IdentityConstants.ExternalScheme;
                        });
                        break;
                }
            }
        }

        private void ConfigureAuthentication(ServiceConfigurationContext context)
        {
            context.Services.ForwardIdentityAuthenticationForBearer(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
            context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
            {
                options.IsDynamicClaimsEnabled = true;
            });
        }

        private void ConfigureAuditing()
        {
            // C.1a 实体历史：仅跟踪 Identity 管理对象（用户/角色/组织机构）的变更，
            // 粒度按需收紧，避免全量实体历史带来的性能与存储负担。
            // 审计详情页的「实体变更」区块依赖此处开启的 EntityHistorySelectors。
            Configure<AbpAuditingOptions>(options =>
            {
                // 注意：IdentityUser/IdentityRole 需全限定，
                // 与 Microsoft.AspNetCore.Identity 的同名类型区分（CS0104）
                options.EntityHistorySelectors.Add(new NamedTypeSelector(
                    "Admin.IdentityEntities",
                    type => type == typeof(Volo.Abp.Identity.IdentityUser)
                         || type == typeof(Volo.Abp.Identity.IdentityRole)
                         || type == typeof(Volo.Abp.Identity.OrganizationUnit)));
            });
        }

        private void ConfigureTenantResolution()
        {
            // 租户解析链：登录页表单 / 切换器写 __tenant cookie，这里确保
            // 查询串、cookie、请求头三个解析贡献者都在（ABP 默认包含，显式声明以保证契约）。
            Configure<AbpTenantResolveOptions>(options =>
            {
                void AddIfMissing(Func<ITenantResolveContributor> factory, Type contributorType)
                {
                    if (options.TenantResolvers.All(r => r.GetType() != contributorType))
                    {
                        options.TenantResolvers.Add(factory());
                    }
                }

                AddIfMissing(() => new QueryStringTenantResolveContributor(), typeof(QueryStringTenantResolveContributor));
                AddIfMissing(() => new CookieTenantResolveContributor(), typeof(CookieTenantResolveContributor));
                AddIfMissing(() => new HeaderTenantResolveContributor(), typeof(HeaderTenantResolveContributor));
            });
        }

        private void ConfigureVirtualFileSystem(IWebHostEnvironment hostingEnvironment)
        {
            Configure<AbpVirtualFileSystemOptions>(options =>
            {
                options.FileSets.AddEmbedded<AdminWebModule>();

                if (hostingEnvironment.IsDevelopment())
                {
                    options.FileSets.ReplaceEmbeddedByPhysical<AdminDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}Admin.Domain.Shared", Path.DirectorySeparatorChar)));
                    options.FileSets.ReplaceEmbeddedByPhysical<AdminDomainModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}Admin.Domain", Path.DirectorySeparatorChar)));
                    options.FileSets.ReplaceEmbeddedByPhysical<AdminApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}Admin.Application.Contracts", Path.DirectorySeparatorChar)));
                    options.FileSets.ReplaceEmbeddedByPhysical<AdminApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}Admin.Application", Path.DirectorySeparatorChar)));
                    options.FileSets.ReplaceEmbeddedByPhysical<AdminHttpApiModule>(Path.Combine(hostingEnvironment.ContentRootPath, string.Format("..{0}Admin.HttpApi", Path.DirectorySeparatorChar)));
                    options.FileSets.ReplaceEmbeddedByPhysical<AdminWebModule>(hostingEnvironment.ContentRootPath);
                }
            });
        }

        private void ConfigureAutoApiControllers()
        {
            Configure<AbpAspNetCoreMvcOptions>(options =>
            {
                //自动 API 控制器
                //options.ConventionalControllers.Create(typeof(AdminApplicationModule).Assembly);
            });
        }

        private void ConfigureSwaggerServices(IServiceCollection services)
        {
            services.AddAbpSwaggerGen(
                options =>
                {
                    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Admin API", Version = "v1" });
                    options.DocInclusionPredicate((docName, description) => true);
                    options.CustomSchemaIds(type => type.FullName);
                }
            );
        }

        public override void OnApplicationInitialization(ApplicationInitializationContext context)
        {
            var app = context.GetApplicationBuilder();
            var env = context.GetEnvironment();

            app.UseForwardedHeaders();

            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }

            app.UseAbpRequestLocalization();

            if (!env.IsDevelopment())
            {
                app.UseErrorPage();
                app.UseHsts();
            }

            app.UseCorrelationId();
            app.UseRouting();
            app.MapAbpStaticAssets();

            app.UseAbpSecurityHeaders();
            app.UseAuthentication();
            app.UseAbpOpenIddictValidation();

            if (MultiTenancyConsts.IsEnabled)
            {
                app.UseMultiTenancy();
            }

            app.UseUnitOfWork();
            app.UseDynamicClaims();

            // A.5 自管会话：每请求校验会话绑定 Cookie（被强制下线即登出），并节流刷新最近访问
            app.UseWebIdentitySessions();

            app.UseAuthorization();
            app.UseSwagger();
            app.UseAbpSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/v1/swagger.json", "Admin API");
            });
            app.UseAuditing();
            app.UseAbpSerilogEnrichers();
            app.UseConfiguredEndpoints(endpoints =>
            {
                // 配置路由
                endpoints.MapControllerRoute(
                    name: "defaultArea",
                    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");

                endpoints.MapControllerRoute(
                    name: "default",
                    pattern: "{controller=Home}/{action=Index}/{id?}");
            });
        }
    }
}
