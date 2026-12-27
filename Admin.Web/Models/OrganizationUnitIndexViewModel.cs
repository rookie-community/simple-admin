namespace Admin.Web.Models;

/// <summary>
/// 组织架构页视图模型：携带当前登录用户的按钮级权限，
/// 控制顶部工具条（新增 / 编辑 / 删除）与成员 / 角色表工具条（添加 / 移除）的显隐。
/// </summary>
public class OrganizationUnitIndexViewModel
{
    public bool CanCreate { get; set; }

    public bool CanUpdate { get; set; }

    public bool CanDelete { get; set; }

    public bool CanManageMembers { get; set; }
}
