using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using SmartSchool.Application.Common.Settings;

namespace SmartSchool.API.Extensions;

public static class AuthenticationExtensions
{
    /// <summary>
    /// Nama policy untuk endpoint khusus wali murid (login lewat MOBILE).
    /// </summary>
    public const string GuardianPolicy = "GuardianOnly";

    /// <summary>
    /// Validasi token JWT hasil api/auth/login. Saat ini hanya endpoint yang
    /// diberi [Authorize] (api/wali) yang memeriksa token; endpoint lain
    /// tetap terbuka seperti sebelumnya.
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwt = configuration
            .GetSection(JwtSettings.SectionName)
            .Get<JwtSettings>()
            ?? throw new InvalidOperationException(
                "Konfigurasi Jwt belum diisi.");

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = jwt.Issuer,
                        ValidateAudience = true,
                        ValidAudience = jwt.Audience,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(
                            Encoding.UTF8.GetBytes(jwt.Key)),
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromMinutes(1)
                    };
            });

        services.AddAuthorization(options =>
        {
            // Nama role di tabel roles dibandingkan tanpa peduli huruf besar/kecil,
            // sama seperti AuthService.
            options.AddPolicy(GuardianPolicy, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireAssertion(ctx =>
                        ctx.User.FindAll(ClaimTypes.Role).Any(c =>
                            string.Equals(
                                c.Value,
                                "GUARDIAN",
                                StringComparison.OrdinalIgnoreCase)) &&
                        ctx.User.FindFirstValue("client_type") == "MOBILE"));
        });

        return services;
    }
}
