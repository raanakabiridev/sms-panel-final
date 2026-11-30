using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmsPanel.Application;
using SmsPanel.Infrastructure;

namespace SmsPanel.Api;

[ApiController,EnableRateLimiting("auth"),Route("api/auth")]
public sealed class AuthController(ILoginService service,IWebHostEnvironment environment) : ControllerBase
{
    private const string Cookie = "ml_refresh";
    public sealed record RequestInput(string Phone);
    public sealed record VerifyInput(string Phone,string Code);

    [HttpPost("otp")]
    public async Task<IActionResult> RequestOtp(RequestInput input,CancellationToken ct)
    {
        await service.Request(input.Phone,ct);
        return Accepted();
    }

    [HttpPost("verify")]
    public async Task<IActionResult> Verify(VerifyInput input,CancellationToken ct) => Session(await service.Verify(input.Phone,input.Code,ct));

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct) => Session(await service.Refresh(
        Request.Cookies[Cookie] ?? throw new PanelException("InvalidSession",401),ct));

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (Request.Cookies[Cookie] is { } token) await service.Revoke(token,ct);
        Response.Cookies.Delete(Cookie,Options());
        return NoContent();
    }

    private IActionResult Session(AuthResult result)
    {
        Response.Cookies.Append(Cookie,result.RefreshToken,Options());
        return Ok(new { result.AccessToken,result.User });
    }

    private CookieOptions Options() => new()
    {
        HttpOnly = true, Secure = !environment.IsDevelopment() || Request.IsHttps,
        SameSite = SameSiteMode.Strict, Path = "/api/auth", MaxAge = TimeSpan.FromDays(14), IsEssential = true
    };
}
