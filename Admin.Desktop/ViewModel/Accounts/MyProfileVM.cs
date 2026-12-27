using Admin.Desktop.Tools;
using Admin.Desktop.View.Accounts;
using Admin.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using System.Configuration;
using System.Diagnostics;
using Volo.Abp.Account;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;
using SecDisableTwoFactorInput = Admin.Security.DisableTwoFactorInput;

namespace Admin.Desktop.ViewModel.Accounts
{
    public partial class MyProfileVM : ObservableValidator, ITransientDependency
    {
        private readonly IProfileAppService _profileAppService;
        private readonly IAdminProfileSecurityAppService _profileSecurityService;
        private readonly ILogger<MyProfileVM> _logger;

        [Required]
        [ObservableProperty]
        public partial string CurrentPassword { get; set; } = null!;

        [Required(ErrorMessage = "请输入新密码")]
        [MinLength(6, ErrorMessage = "密码长度至少6位")]
        [ObservableProperty]
        public partial string NewPassword { get; set; } = null!;

        [Required]
        [CustomValidation(typeof(MyProfileVM), nameof(ValidateConfirmPassword))]
        [ObservableProperty]
        public partial string ConfirmPassword { get; set; } = null!;

        [ObservableProperty]
        public partial ProfileDto Profile { get; set; } = null!;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        // ---------------- 安全中心 ----------------

        [ObservableProperty]
        public partial MySecurityInfoDto SecurityInfo { get; set; } = new();

        [ObservableProperty]
        public partial string EmailCode { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string PhoneCode { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string EmailStatusText { get; set; } = "未验证";

        [ObservableProperty]
        public partial string PhoneStatusText { get; set; } = "未验证";

        [ObservableProperty]
        public partial string TwoFactorStatusText { get; set; } = "未启用";

        // ---------------- 两步验证 ----------------

        [ObservableProperty]
        public partial TwoFactorSetupDto TwoFactorSetup { get; set; } = new();

        [ObservableProperty]
        public partial string TwoFactorCode { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string RecoveryCodesText { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string DisableTwoFactorPassword { get; set; } = string.Empty;

        // ---------------- 我的会话 / 安全日志 ----------------

        [ObservableProperty]
        public partial ObservableCollection<MySessionDto> Sessions { get; set; } = new();

        [ObservableProperty]
        public partial ObservableCollection<MySecurityLogDto> Logs { get; set; } = new();

        // ---------------- 偏好设置 ----------------

        [ObservableProperty]
        public partial ObservableCollection<LanguageOptionDto> TimeZones { get; set; } = new();

        [ObservableProperty]
        public partial ObservableCollection<LanguageOptionDto> Languages { get; set; } = new();

        [ObservableProperty]
        public partial LanguageOptionDto SelectedTimeZone { get; set; } = null!;

        [ObservableProperty]
        public partial LanguageOptionDto SelectedLanguage { get; set; } = null!;

        public MyProfileView Owner { get; private set; } = null!;

        public MyProfileVM(
            IProfileAppService profileAppService,
            IAdminProfileSecurityAppService profileSecurityService,
            ILogger<MyProfileVM> logger)
        {
            _profileAppService = profileAppService;
            _profileSecurityService = profileSecurityService;
            _logger = logger;
        }

        internal async Task InitialAsync(MyProfileView owner)
        {
            Owner = owner;
            await LoadProfileAsync();
            await LoadSecurityAsync();
            await LoadPreferencesAsync();
            await LoadSessionsAsync();
            await LoadLogsAsync();
        }

        [RelayCommand]
        private async Task UpdatePasswordAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                ValidateAllProperties();
                if (HasErrors)
                {
                    return;
                }
                await _profileAppService.ChangePasswordAsync(new ChangePasswordInput
                {
                    CurrentPassword = CurrentPassword,
                    NewPassword = NewPassword,
                });
                Growl.Success("更新成功");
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
        private async Task UpdateProfile()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileAppService.UpdateAsync(new UpdateProfileDto
                {
                    UserName = Profile.UserName,
                    Name = Profile.Name,
                    Surname = Profile.Surname,
                    Email = Profile.Email,
                    PhoneNumber = Profile.PhoneNumber,
                });
                Growl.Success("更新成功");
                // 修改邮箱/手机号后确认状态会变化，重新拉取安全信息
                await LoadSecurityAsync();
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
        private async Task ResetProfileAsync()
        {
            await LoadProfileAsync();
        }

        // ------------------------------------------------------------------
        // 邮箱 / 手机确认
        // ------------------------------------------------------------------

        [RelayCommand]
        private async Task SendEmailCodeAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var sent = await _profileSecurityService.SendEmailConfirmCodeAsync();
                Growl.Success($"验证码已发送至 {sent.Target}，{sent.ExpiresInSeconds / 60} 分钟内有效");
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
        private async Task ConfirmEmailAsync()
        {
            if (string.IsNullOrWhiteSpace(EmailCode))
            {
                MessageBox.Warning("请输入邮箱验证码");
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileSecurityService.ConfirmEmailAsync(new ConfirmCodeInput { Code = EmailCode.Trim() });
                EmailCode = string.Empty;
                Growl.Success("邮箱验证成功");
                await LoadSecurityAsync();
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
        private async Task SendPhoneCodeAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var sent = await _profileSecurityService.SendPhoneConfirmCodeAsync();
                Growl.Success($"验证码已发送至 {sent.Target}，请尽快使用");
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
        private async Task ConfirmPhoneAsync()
        {
            if (string.IsNullOrWhiteSpace(PhoneCode))
            {
                MessageBox.Warning("请输入手机验证码");
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileSecurityService.ConfirmPhoneAsync(new ConfirmCodeInput { Code = PhoneCode.Trim() });
                PhoneCode = string.Empty;
                Growl.Success("手机号验证成功");
                await LoadSecurityAsync();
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

        // ------------------------------------------------------------------
        // 两步验证（认证器 TOTP）
        // ------------------------------------------------------------------

        [RelayCommand]
        private async Task SetupTwoFactorAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                TwoFactorSetup = await _profileSecurityService.SetupTwoFactorAsync();
                Growl.Info("已生成认证器密钥，请在认证器应用中添加后输入动态码完成启用");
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
        private async Task EnableTwoFactorAsync()
        {
            if (string.IsNullOrWhiteSpace(TwoFactorCode))
            {
                MessageBox.Warning("请输入认证器动态码");
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var result = await _profileSecurityService.EnableTwoFactorAsync(new EnableTwoFactorInput
                {
                    Code = TwoFactorCode.Trim()
                });
                RecoveryCodesText = string.Join(Environment.NewLine, result.RecoveryCodes);
                TwoFactorCode = string.Empty;
                Growl.Success("两步验证已启用，请妥善保存恢复码（仅显示一次）");
                await LoadSecurityAsync();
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
        private async Task DisableTwoFactorAsync()
        {
            // 本地密码帐号必须提供当前密码；纯外部登录帐号无需密码（服务端会忽略空密码）
            if (SecurityInfo.HasPassword && string.IsNullOrWhiteSpace(DisableTwoFactorPassword))
            {
                MessageBox.Warning("关闭两步验证需输入当前密码");
                return;
            }

            if (MessageBox.Ask("确认关闭两步验证？将清除认证器密钥与恢复码。") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileSecurityService.DisableTwoFactorAsync(new SecDisableTwoFactorInput
                {
                    Password = string.IsNullOrWhiteSpace(DisableTwoFactorPassword) ? null : DisableTwoFactorPassword
                });
                DisableTwoFactorPassword = string.Empty;
                RecoveryCodesText = string.Empty;
                TwoFactorSetup = new TwoFactorSetupDto();
                Growl.Success("已关闭两步验证");
                await LoadSecurityAsync();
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

        // ------------------------------------------------------------------
        // 我的会话
        // ------------------------------------------------------------------

        [RelayCommand]
        private async Task RefreshSessionsAsync()
        {
            await LoadSessionsAsync();
        }

        [RelayCommand]
        private async Task RevokeSessionAsync(MySessionDto session)
        {
            if (session == null || MessageBox.Ask("确认注销该会话？对应设备将需要重新登录。") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileSecurityService.RevokeSessionAsync(new RevokeMySessionInput
                {
                    SessionId = session.SessionId,
                    CurrentSessionId = TokenManager.SessionId
                });
                Growl.Success("已注销该会话");
                await LoadSessionsAsync();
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
        private async Task RevokeOtherSessionsAsync()
        {
            if (MessageBox.Ask("确认注销除当前设备外的其他全部会话？") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileSecurityService.RevokeOtherSessionsAsync(new RevokeOtherMySessionsInput
                {
                    CurrentSessionId = TokenManager.SessionId
                });
                Growl.Success("已注销其他会话");
                await LoadSessionsAsync();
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

        // ------------------------------------------------------------------
        // 我的安全日志
        // ------------------------------------------------------------------

        [RelayCommand]
        private async Task RefreshLogsAsync()
        {
            await LoadLogsAsync();
        }

        // ------------------------------------------------------------------
        // 偏好设置（用户级：时区 / 界面语言）
        // ------------------------------------------------------------------

        [RelayCommand]
        private async Task SavePreferencesAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileSecurityService.SavePreferencesAsync(new SaveMyPreferencesInput
                {
                    TimeZone = SelectedTimeZone?.Value,
                    DefaultLanguage = SelectedLanguage?.Value
                });
                Growl.Success("偏好设置已保存");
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

        // ------------------------------------------------------------------
        // 第三方帐号
        // ------------------------------------------------------------------

        [RelayCommand]
        private async Task RemoveLoginAsync(AdminUserLoginDto login)
        {
            if (login == null || MessageBox.Ask($"确认解绑第三方帐号「{login.ProviderDisplayName}」？") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileSecurityService.RemoveExternalLoginAsync(new RemoveMyExternalLoginInput
                {
                    LoginProvider = login.LoginProvider,
                    ProviderKey = login.ProviderKey
                });
                Growl.Success("已解绑第三方帐号");
                await LoadSecurityAsync();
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

        /// <summary>
        /// 在系统浏览器中打开 Web 端个人中心完成第三方帐号的绑定（OAuth 授权跳转只能在浏览器完成）。
        /// </summary>
        [RelayCommand]
        private void OpenWebBinding()
        {
            var webUrl = ConfigurationManager.AppSettings["WebUrl"];
            if (string.IsNullOrWhiteSpace(webUrl))
            {
                MessageBox.Info("未配置 Web 端地址：请在 App.config 中补充 WebUrl（例如 https://localhost:44301）后重试。", "提示");
                return;
            }

            try
            {
                var address = webUrl.TrimEnd('/') + "/Account/Login";
                Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // 加载
        // ------------------------------------------------------------------

        private async Task LoadProfileAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                Profile = await _profileAppService.GetAsync();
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

        private async Task LoadSecurityAsync()
        {
            try
            {
                SecurityInfo = await _profileSecurityService.GetAsync();
                EmailStatusText = SecurityInfo.EmailConfirmed ? "已验证" : "未验证";
                PhoneStatusText = SecurityInfo.PhoneNumberConfirmed ? "已验证" : "未验证";
                TwoFactorStatusText = SecurityInfo.TwoFactorEnabled ? "已启用" : "未启用";
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
        }

        private async Task LoadPreferencesAsync()
        {
            try
            {
                var preferences = await _profileSecurityService.GetPreferencesAsync();
                var defaultOption = new LanguageOptionDto { Value = string.Empty, DisplayName = "（使用系统默认）" };

                var zones = new List<LanguageOptionDto> { defaultOption };
                zones.AddRange(preferences.TimeZones);
                TimeZones = new ObservableCollection<LanguageOptionDto>(zones);

                var langs = new List<LanguageOptionDto> { new() { Value = string.Empty, DisplayName = "（使用系统默认）" } };
                langs.AddRange(preferences.Languages);
                Languages = new ObservableCollection<LanguageOptionDto>(langs);

                SelectedTimeZone = TimeZones.FirstOrDefault(x => x.Value == preferences.TimeZone) ?? TimeZones[0];
                SelectedLanguage = Languages.FirstOrDefault(x => x.Value == preferences.DefaultLanguage) ?? Languages[0];
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
        }

        private async Task LoadSessionsAsync()
        {
            try
            {
                var sessions = await _profileSecurityService.GetSessionsAsync(new GetMySessionsInput
                {
                    CurrentSessionId = TokenManager.SessionId
                });
                Sessions = new ObservableCollection<MySessionDto>(sessions);
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
        }

        private async Task LoadLogsAsync()
        {
            try
            {
                var result = await _profileSecurityService.GetSecurityLogsAsync(new GetMySecurityLogsInput
                {
                    SkipCount = 0,
                    MaxResultCount = 50
                });
                Logs = new ObservableCollection<MySecurityLogDto>(result.Items);
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
        }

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

        public static ValidationResult ValidateConfirmPassword(string confirmPasswordValue, ValidationContext context)
        {
            var instance = (MyProfileVM)context.ObjectInstance;
            if (confirmPasswordValue != instance.NewPassword)
            {
                return new ValidationResult("两次输入的密码不一致！");
            }
            return ValidationResult.Success!;
        }
    }
}
