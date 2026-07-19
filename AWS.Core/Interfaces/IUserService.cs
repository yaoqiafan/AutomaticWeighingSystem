using AWS.Core.Entities;

namespace AWS.Core.Interfaces;

public interface IUserService
{
    User? CurrentUser { get; }
    /// <summary>已登录任意用户（操作员及以上）。</summary>
    bool IsOperator { get; }
    /// <summary>管理员及以上（数据安全层面操作）。</summary>
    bool IsAdmin { get; }
    /// <summary>超级用户（软件参数层面操作）。</summary>
    bool IsSuperUser { get; }
    Task<bool> LoginAsync(string username, string password);
    void Logout();
    Task<List<User>> GetAllUsersAsync();
    Task CreateUserAsync(string username, string password, Enums.UserRole role);
    Task UpdatePasswordAsync(int userId, string newPassword);
    Task UpdateUserAsync(int userId, string username, Enums.UserRole role);
    Task SetUserActiveAsync(int userId, bool isActive);
    Task DeleteUserAsync(int userId);
}
