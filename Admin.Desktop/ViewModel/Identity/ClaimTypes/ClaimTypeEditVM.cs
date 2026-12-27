using Admin.Desktop.View.Identity.ClaimTypes;
using Admin.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Identity.ClaimTypes
{
    /// <summary>
    /// 编辑声明类型对话框。名称与内置标记创建后不可修改（只读展示）。
    /// </summary>
    public partial class ClaimTypeEditVM : ObservableValidator, ITransientDependency
    {
        private readonly IAdminOpsAppService _opsAppService;
        private readonly ILogger<ClaimTypeEditVM> _logger;
        private Guid _id;

        [ObservableProperty]
        public partial string Name { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool IsStatic { get; set; }

        [ObservableProperty]
        public partial bool Required { get; set; }

        [ObservableProperty]
        public partial string ValueType { get; set; } = "String";

        [StringLength(512, ErrorMessage = "正则表达式长度不能超过 512 个字符")]
        [ObservableProperty]
        public partial string Regex { get; set; } = string.Empty;

        [StringLength(256, ErrorMessage = "校验提示长度不能超过 256 个字符")]
        [ObservableProperty]
        public partial string RegexDescription { get; set; } = string.Empty;

        [StringLength(512, ErrorMessage = "说明长度不能超过 512 个字符")]
        [ObservableProperty]
        public partial string Description { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public ObservableCollection<string> ValueTypes { get; } = new() { "String", "Int", "Boolean", "DateTime" };

        public ClaimTypeEditView Owner { get; private set; } = null!;

        public ClaimTypeEditVM(IAdminOpsAppService opsAppService, ILogger<ClaimTypeEditVM> logger)
        {
            _opsAppService = opsAppService;
            _logger = logger;
        }

        internal void Initial(ClaimTypeEditView owner, AdminClaimTypeDto item)
        {
            Owner = owner;
            _id = item.Id;
            Name = item.Name;
            IsStatic = item.IsStatic;
            Required = item.Required;
            ValueType = string.IsNullOrWhiteSpace(item.ValueType) ? "String" : item.ValueType;
            Regex = item.Regex ?? string.Empty;
            RegexDescription = item.RegexDescription ?? string.Empty;
            Description = item.Description ?? string.Empty;
        }

        [RelayCommand]
        private async Task SaveAsync()
        {
            ValidateAllProperties();
            if (HasErrors)
            {
                MessageBox.Warning(GetErrors().FirstOrDefault()?.ErrorMessage ?? "请检查输入项");
                return;
            }

            var input = new SaveAdminClaimTypeInput
            {
                Name = Name.Trim(),
                Required = Required,
                ValueType = ValueType,
                Regex = Regex,
                RegexDescription = RegexDescription,
                Description = Description
            };

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _opsAppService.UpdateClaimTypeAsync(_id, input);
                Owner.DialogResult = true;
                Owner.Close();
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
        private void Cancel()
        {
            Owner.Close();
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
