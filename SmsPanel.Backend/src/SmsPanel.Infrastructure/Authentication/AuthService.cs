using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using SmsPanel.Application;
using SmsPanel.Domain;
using SmsPanel.Persistence;
using StackExchange.Redis;

namespace SmsPanel.Infrastructure;

public record IdentityInfo(long Id,long DepartmentId,string Name,string Role);
public record AuthResult(string AccessToken,string RefreshToken,IdentityInfo User);
public interface ILoginService
{
    Task Request(string phone,CancellationToken ct);
    Task<AuthResult> Verify(string phone,string code,CancellationToken ct);
    Task<AuthResult> Refresh(string refresh,CancellationToken ct);
    Task Revoke(string refresh,CancellationToken ct);
}

public sealed class AuthService(PanelDb db,IConnectionMultiplexer redis,ProviderClient provider,IConfiguration config,
    IHostEnvironment environment) : ILoginService
{
    private static readonly TimeSpan OtpTtl = TimeSpan.FromMinutes(5);
    private readonly IDatabase cache = redis.GetDatabase();
    private string Secret => config["Auth:SigningKey"]!;
    private string? DevCode => environment.IsDevelopment() ? config["Auth:DevelopmentOtp"] : null;

    public async Task Request(string phone,CancellationToken ct)
    {
        Validate(phone);
        var key = "ml:otp:" + phone;
        if (!await cache.StringSetAsync(key + ":cooldown","1",TimeSpan.FromSeconds(60),when:When.NotExists)) return;
        var user = await db.Users.AsNoTracking().Where(x => x.Phone == phone && x.Active).Select(x => x.Id).SingleOrDefaultAsync(ct);
        if (user == 0) return;
        var code = DevCode ?? RandomNumberGenerator.GetInt32(100000,1000000).ToString();
        await cache.ScriptEvaluateAsync("""
            redis.call('DEL',KEYS[1])
            redis.call('HSET',KEYS[1],'digest',ARGV[1],'left',5)
            return redis.call('EXPIRE',KEYS[1],ARGV[2])
            """,[key],[Digest(phone,code),(long)OtpTtl.TotalSeconds]);
        if (DevCode is not null) return;
        var operation = config.GetSection("Auth:OtpProvider").Get<ProviderOperation>() ?? throw new PanelException("OtpUnavailable",503);
        var outcome = await provider.Send(operation,phone,$"کد ورود چرم مشهد: {code}",ct);
        if (outcome.Status == "Failed") await cache.KeyDeleteAsync(key);
    }

    public async Task<AuthResult> Verify(string phone,string code,CancellationToken ct)
    {
        Validate(phone);
        if (code is null || code.Length != 6 || !code.All(char.IsAsciiDigit)) throw new PanelException("InvalidOtp",401);
        var match = (int)await cache.ScriptEvaluateAsync("""
            local digest=redis.call('HGET',KEYS[1],'digest')
            if not digest then return 0 end
            if digest == ARGV[1] then redis.call('DEL',KEYS[1]); return 1 end
            if redis.call('HINCRBY',KEYS[1],'left',-1) <= 0 then redis.call('DEL',KEYS[1]) end
            return 0
            """,["ml:otp:" + phone],[Digest(phone,code)]);
        if (match != 1) throw new PanelException("InvalidOtp",401);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Phone == phone && x.Active,ct)
            ?? throw new PanelException("InvalidOtp",401);
        var result = Issue(user);
        db.Activities.Add(PanelRepository.Audit(new(user.Id,user.DepartmentId,user.Role),"auth.login",user.Id,user.DepartmentId));
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<AuthResult> Refresh(string refresh,CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refresh) || refresh.Length > 256) throw new PanelException("InvalidSession",401);
        var hash = PanelRepository.Hash(refresh);
        var now = DateTimeOffset.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var session = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x => x.Hash == hash && x.ExpiresAt > now,ct);
        if (session is null || await db.Sessions.Where(x => x.Id == session.Id).ExecuteDeleteAsync(ct) != 1)
            throw new PanelException("InvalidSession",401);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == session.UserId && x.Active,ct)
            ?? throw new PanelException("InvalidSession",401);
        var result = Issue(user);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task Revoke(string refresh,CancellationToken ct)
    {
        var hash = PanelRepository.Hash(refresh);
        await db.Sessions.Where(x => x.Hash == hash).ExecuteDeleteAsync(ct);
    }

    private AuthResult Issue(User user)
    {
        var random = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(48));
        db.Sessions.Add(new RefreshSession { UserId = user.Id, Hash = PanelRepository.Hash(random), ExpiresAt = DateTimeOffset.UtcNow.AddDays(14) });
        var token = new JwtSecurityToken("sms-panel","sms-panel-web",
            [new("sub",user.Id.ToString()),new("department",user.DepartmentId.ToString()),new("role",user.Role)],
            expires:DateTime.UtcNow.AddMinutes(10),signingCredentials:new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret)),SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(token),random,new(user.Id,user.DepartmentId,user.Name,user.Role));
    }

    private string Digest(string phone,string code) => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret),
        Encoding.UTF8.GetBytes(phone + ":" + code)));
    private static void Validate(string phone)
    {
        if (phone is null || !PanelRules.Mobile.IsMatch(phone)) throw new PanelException("InvalidInput");
    }
}
