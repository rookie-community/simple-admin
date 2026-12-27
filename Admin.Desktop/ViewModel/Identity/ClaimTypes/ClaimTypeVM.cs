using Admin.Desktop.Tools;
using Admin.Desktop.View.Identity.ClaimTypes;
using Admin.Permissions;
using Admin.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Windows;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Identity.ClaimTypes
{
    /// <summary>
    /// 声明类型管理（对应 Web 端 /Admin/ClaimTypes）。
    /// 走共享应用服务 IAdminOpsAppService（权限口径与 Web 一致：Admin.ClaimTypes 及按钮级子权限）。
    /// 新增与编辑均走独立弹窗。
    /// </summary>
    public partial class ClaimTypeVM : ObservableObject, ITransientDependency
    {
        private readonly IAdminOpsAppService _opsAppService;
        private readonly ILogger<ClaimTypeVM> _logger;

        [ObservableProperty]
        public partial ObservableCollection<AdminClaimTypeDto> Items { get; set; } = new();

        [ObservableProperty]
        public partial string Filter { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        /// <summary>按钮键名 -> 权限编码 的映射，键名需与 ClaimTypeView 中 Visibility="{Binding BtnPerms[键名]}" 一致。</summary>
        private static readonly Dictionary<string, string> BtnPermissionMap = new()
        {
            { "NewItem", AdminPermissions.ClaimTypeActions.Create },
            { "Edit", AdminPermissions.ClaimTypeActions.Update },
            { "Delete", AdminPermissions.ClaimTypeActions.Delete },
        };

        /// <summary>按钮可见性字典（XAML 中 Visibility="{Binding BtnPerms[键名]}"）。</summary>
        [ObservableProperty]
        public partial Dictionary<string, Visibility> BtnPerms { get; set; } = new();

        public ClaimTypeView Owner { get; private set; } = null!;

        public ClaimTypeVM(IAdminOpsAppService opsAppService, ILogger<ClaimTypeVM> logger)
        {
            _opsAppService = opsAppService;
            _logger = logger;
            BtnPerms = ButtonPermissionBuilder.Build(BtnPermissionMap);
        }

        internal async Task InitialAsync(ClaimTypeView owner)
        {
            Owner = owner;
            await LoadAsync();
        }

        [RelayCommand]
        private async Task SearchAsync()
        {
            await LoadAsync();
        }

        [RelayCommand]
        private async Task ResetAsync()
        {
            Filter = string.Empty;
            await LoadAsync();
        }

        /// <summary>新增走独立弹窗（ClaimTypeCreateView），成功后刷新列表。</summary>
        [RelayCommand]
        private async Task NewItemAsync()
        {
            try
            {
                var view = new ClaimTypeCreateView();
                if (view.ShowDialog() == true)
                {
                    Growl.Success("声明类型已创建");
                    await LoadAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
        }

        /// <summary>编辑走独立弹窗（ClaimTypeEditView），成功后刷新列表。</summary>
        [RelayCommand]
        private async Task EditAsync(Guid id)
        {
            var item = Items.FirstOrDefault(x => x.Id == id);
            if (item == null)
            {
                return;
            }

            try
            {
                var view = new ClaimTypeEditView(item);
                if (view.ShowDialog() == true)
                {
                    Growl.Success("声明类型已更新");
                    await LoadAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
        }

        [RelayCommand]
        private async Task DeleteAsync(Guid id)
        {
            var item = Items.FirstOrDefault(x => x.Id == id);
            if (item == null)
            {
                return;
            }

            if (item.IsStatic)
            {
                MessageBox.Warning("内置声明类型不可删除");
                return;
            }

            if (MessageBox.Ask($"确认删除声明类型「{item.Name}」？") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _opsAppService.DeleteClaimTypeAsync(id);
                Growl.Success("声明类型已删除");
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

        private async Task LoadAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var result = await _opsAppService.GetClaimTypesAsync(new GetAdminClaimTypesInput
                {
                    Filter = Filter,
                    MaxResultCount = 200
                });
                Items = new ObservableCollection<AdminClaimTypeDto>(result.Items);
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

        private static void ShowError(Exception ex)
        {
            if (ex is AbpRemoteCallException remote)
            {
                MessageBox.Error(string.IsNullOrWhiteSpace(remote.Message) ? remote.Details : remote.Message);
                return;
            }

            MessageBox.Error(ex.Message);
        }
    }
}
