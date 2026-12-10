using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.Identity.Application.Roles;
using OrderManagement.Identity.Application.Users;
using OrderManagement.Identity.Infrastructure.Persistence;
using OrderManagement.Identity.Infrastructure.Security;
using OrderManagement.Identity.Infrastructure.Seeding;

namespace OrderManagement.Identity.Infrastructure;

/// <summary>Login, tokens, users, roles and permissions.</summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IPermissionRepository, PermissionRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IOneTimeTokenRepository, OneTimeTokenRepository>();

        services.AddScoped<OneTimeTokenService>();
        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        services.AddScoped<RoleService>();

        services.AddScoped<RbacSeeder>();
        services.AddScoped<AccountSeeder>();
        return services;
    }
}
