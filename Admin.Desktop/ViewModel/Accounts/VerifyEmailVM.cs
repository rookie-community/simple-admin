using Admin.Desktop.View.Accounts;
using Admin.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Accounts
{
    /// <summary>
    /// 邮箱验证窗口（登录前使用）：按邮箱发送 6 位验证码并确认邮箱。
    /// 与 Web 端 /Account/VerifyEmail 走同一套匿名应用服务接口。
    /// </summary>
    public partial class VerifyEmailVM : ObservableObject, ITransientDependency
    {
        private readonly IAdminProfileSecurityAppService _profileSecurityService;
        private readonly ILogger<VerifyEmailVM> _logger;

        [ObservableProperty]
        public partial string Email { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string Code { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public VerifyEmailView Owner { get; private set; } = null!;

        public VerifyEmailVM(IAdminProfileSecurityAppService profileSecurityService, ILogger<VerifyEmailVM> logger)
        {
            _profileSecurityService = profileSecurityService;
            _logger = logger;
        }

        internal void Initial(VerifyEmailView owner)
        {
            Owner = owner;
        }

        [RelayCommand]
        private async Task SendCodeAsync()
        {
            if (string.IsNullOrWhiteSpace(Email))
            {
                MessageBox.Warning("请输入注册邮箱");
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var sent = await _profileSecurityService.SendEmailConfirmCodeByEmailAsync(new SendEmailConfirmCodeByEmailInput
                {
                    Email = Email.Trim()
                });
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
        private async Task VerifyAsync()
        {
            if (string.IsNullOrWhiteSpace(Email))
            {
                MessageBox.Warning("请输入注册邮箱");
                return;
            }

            if (string.IsNullOrWhiteSpace(Code))
            {
                MessageBox.Warning("请输入 6 位验证码");
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _profileSecurityService.ConfirmEmailByEmailAsync(new ConfirmEmailByEmailInput
                {
                    Email = Email.Trim(),
                    Code = Code.Trim()
                });
                Growl.Success("邮箱验证成功，请返回登录");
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
}
