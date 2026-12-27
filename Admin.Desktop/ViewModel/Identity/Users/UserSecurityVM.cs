using Admin.Desktop.View.Identity.Users;
using Admin.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Identity.Users
{
    /// <summary>
    /// 用户安全窗口：解锁 / 重置两步验证 / 外部登录 / 自定义声明 / 登录会话 / 组织单元。
    /// 所有操作都走共享应用服务 IAdminUserSecurityAppService（Web 端用户详情页使用同一套逻辑）。
    /// </summary>
    public partial class UserSecurityVM : ObservableObject, ITransientDependency
    {
        private readonly IAdminUserSecurityAppService _userSecurityAppService;
        private readonly ILogger<UserSecurityVM> _logger;
        private Guid _userId;

        [ObservableProperty]
        public partial AdminUserSecurityInfoDto Info { get; set; } = new();

        /// <summary>锁定状态的中文描述（供界面直接绑定）。</summary>
        [ObservableProperty]
        public partial string LockoutStatusText { get; set; } = "正常";

        [ObservableProperty]
        public partial ObservableCollection<AdminUserLoginDto> Logins { get; set; } = new();

        [ObservableProperty]
        public partial ObservableCollection<AdminUserClaimDto> Claims { get; set; } = new();

        [ObservableProperty]
        public partial ObservableCollection<AdminUserSessionDto> Sessions { get; set; } = new();

        [ObservableProperty]
        public partial ObservableCollection<SelectableOrgUnit> OrganizationUnits { get; set; } = new();

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public UserSecurityView Owner { get; private set; } = null!;

        public UserSecurityVM(IAdminUserSecurityAppService userSecurityAppService, ILogger<UserSecurityVM> logger)
        {
            _userSecurityAppService = userSecurityAppService;
            _logger = logger;
        }

        internal async Task InitialAsync(UserSecurityView owner, Guid userId)
        {
            Owner = owner;
            _userId = userId;
            await LoadAsync();
        }

        private async Task LoadAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                Info = await _userSecurityAppService.GetAsync(_userId);
                LockoutStatusText = Info.IsLockedOut ? "已锁定（登录将被拒绝）" : "正常";
                Logins = new ObservableCollection<AdminUserLoginDto>(Info.Logins);
                Claims = new ObservableCollection<AdminUserClaimDto>(Info.Claims);
                Sessions = new ObservableCollection<AdminUserSessionDto>(Info.Sessions);

                var selected = Info.OrganizationUnits.Select(x => x.Id).ToHashSet();
                OrganizationUnits = new ObservableCollection<SelectableOrgUnit>(
                    Info.AllOrganizationUnits.Select(x => new SelectableOrgUnit
                    {
                        Id = x.Id,
                        DisplayName = x.DisplayName,
                        Code = x.Code,
                        IsSelected = selected.Contains(x.Id)
                    }));
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task UnlockAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _userSecurityAppService.UnlockAsync(new AdminUserSecurityActionInput { UserId = _userId });
                Growl.Success("已解除锁定并清零失败次数");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task ResetTwoFactorAsync()
        {
            if (MessageBox.Ask("确认重置该用户的两步验证？将关闭两步验证并清除认证器密钥与恢复码。") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _userSecurityAppService.ResetTwoFactorAsync(new AdminUserSecurityActionInput { UserId = _userId });
                Growl.Success("已重置两步验证");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task RemoveLoginAsync(AdminUserLoginDto login)
        {
            if (login == null || MessageBox.Ask($"确认解绑外部登录「{login.ProviderDisplayName}」？") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _userSecurityAppService.RemoveLoginAsync(new AdminUserRemoveLoginInput
                {
                    UserId = _userId,
                    LoginProvider = login.LoginProvider,
                    ProviderKey = login.ProviderKey
                });
                Growl.Success("已解绑外部登录");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private void AddClaim()
        {
            Claims.Add(new AdminUserClaimDto());
        }

        [RelayCommand]
        private void RemoveClaim(AdminUserClaimDto claim)
        {
            if (claim != null)
            {
                Claims.Remove(claim);
            }
        }

        [RelayCommand]
        private async Task SaveClaimsAsync()
        {
            var items = Claims
                .Where(x => !string.IsNullOrWhiteSpace(x.Type))
                .Select(x => new AdminUserClaimDto { Type = x.Type.Trim(), Value = (x.Value ?? string.Empty).Trim() })
                .ToList();

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _userSecurityAppService.UpdateClaimsAsync(new AdminUserUpdateClaimsInput
                {
                    UserId = _userId,
                    Claims = items
                });
                Growl.Success("自定义声明已保存");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task RevokeSessionAsync(AdminUserSessionDto session)
        {
            if (session == null || MessageBox.Ask("确认注销该会话？对应设备将需要重新登录。") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _userSecurityAppService.RevokeSessionAsync(new AdminUserSessionActionInput
                {
                    UserId = _userId,
                    SessionId = session.SessionId
                });
                Growl.Success("已注销该会话");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task RevokeAllSessionsAsync()
        {
            if (MessageBox.Ask("确认注销该用户的全部登录会话？") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _userSecurityAppService.RevokeAllSessionsAsync(new AdminUserSecurityActionInput { UserId = _userId });
                Growl.Success("已注销全部会话");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task SaveOrganizationUnitsAsync()
        {
            var ids = OrganizationUnits.Where(x => x.IsSelected).Select(x => x.Id).ToList();

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _userSecurityAppService.UpdateOrganizationUnitsAsync(new AdminUserUpdateOrganizationUnitsInput
                {
                    UserId = _userId,
                    OrganizationUnitIds = ids
                });
                Growl.Success("组织单元归属已保存");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private void Close()
        {
            Owner.Close();
        }

        /// <summary>远程调用异常优先显示服务端业务错误信息（Details）。</summary>
        private static void ShowError(Exception ex)
        {
            if (ex is AbpRemoteCallException remote)
            {
                // 远程业务异常：Message 为服务端 UserFriendlyException 的提示信息
                MessageBox.Error(string.IsNullOrWhiteSpace(remote.Message) ? remote.Details : remote.Message);
                return;
            }

            MessageBox.Error(ex.Message);
        }
    }

    /// <summary>可勾选的组织单元（用于用户归属分配）。</summary>
    public partial class SelectableOrgUnit : ObservableObject
    {
        public Guid Id { get; init; }

        public string DisplayName { get; init; } = string.Empty;

        public string Code { get; init; } = string.Empty;

        [ObservableProperty]
        public partial bool IsSelected { get; set; }
    }
}
