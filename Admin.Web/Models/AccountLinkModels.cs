namespace Admin.Web.Models;

/// <summary>
/// 账户关联 / 用户委托（A.7，自助线）。
/// 数据来源：社区版 IdentityLinkUserManager / IdentityUserDelegationManager（领域层直调，
/// 社区版无对应 AppService）。
/// </summary>
public class LinkedAccountViewModel
{
    public Guid UserId { get; set; }

    public string UserName { get; set; } = string.Empty;

    /// <summary>关联账户所属租户（null = 宿主）。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>对方是关联的发起方（Source）还是被动方（Target）。展示用。</summary>
    public bool IsSource { get; set; }
}

/// <summary>解除关联输入（传对方的 UserId）。</summary>
public class UnlinkInput
{
    public Guid TargetUserId { get; set; }
}

/// <summary>我的委托列表行（我委托给别人的）。</summary>
public class DelegationListDto
{
    public Guid Id { get; set; }

    /// <summary>被委托人（权限的实际使用者）。</summary>
    public Guid TargetUserId { get; set; }

    public string TargetUserName { get; set; } = string.Empty;

    public DateTime StartTime { get; set; }

    public DateTime EndTime { get; set; }

    /// <summary>当前是否处于生效窗口。</summary>
    public bool IsActive { get; set; }
}

/// <summary>新建委托输入（把我的权限在时间段内委托给目标用户）。</summary>
public class CreateDelegationInput
{
    public string TargetUserName { get; set; } = string.Empty;

    /// <summary>yyyy-MM-dd HH:mm:ss（本地时间）。</summary>
    public string StartTime { get; set; } = string.Empty;

    public string EndTime { get; set; } = string.Empty;
}

/// <summary>删除委托输入。</summary>
public class DeleteDelegationInput
{
    public Guid Id { get; set; }
}
