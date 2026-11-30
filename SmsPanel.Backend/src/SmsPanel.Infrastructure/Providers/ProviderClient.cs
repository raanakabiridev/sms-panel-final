using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using SmsPanel.Application;

namespace SmsPanel.Infrastructure;

public sealed record Delivery(string Status,string? Reference = null);

public sealed partial class ProviderClient(HttpClient http,IConfiguration configuration)
{
    private static readonly ActivitySource Tracing = new("SmsPanel.Providers");

    [GeneratedRegex(@"\{\{(PhoneNumber|MessageText)\}\}",RegexOptions.CultureInvariant)]
    private static partial Regex Tokens();

    public bool IsAllowed(Uri url) => url.Scheme == "https" && url.IsDefaultPort && url.UserInfo.Length == 0 &&
        (configuration.GetSection("Sms:AllowedHosts").Get<string[]>() ?? []).Contains(url.IdnHost,StringComparer.OrdinalIgnoreCase);

    public async Task<Delivery> Send(ProviderOperation op,string phone,string text,CancellationToken ct)
    {
        if (!Uri.TryCreate(op.Url,UriKind.Absolute,out var uri) || !IsAllowed(uri)) return new("Failed");
        using var activity = Tracing.StartActivity("sms.provider.send",ActivityKind.Client);
        activity?.SetTag("server.address",uri.IdnHost);
        activity?.SetTag("http.request.method",op.Method);
        string Expand(string value) => Tokens().Replace(value,m => m.Groups[1].Value == "PhoneNumber" ? phone : text);
        using var request = new HttpRequestMessage(new HttpMethod(op.Method),
            QueryHelpers.AddQueryString(uri.AbsoluteUri,(op.Params ?? []).ToDictionary(x => x.Key,x => (string?)Expand(x.Value))));
        try
        {
            if (!string.IsNullOrWhiteSpace(op.Body))
            {
                var body = ReplaceStrings(JsonNode.Parse(op.Body),Expand);
                request.Content = new StringContent(body?.ToJsonString() ?? "null",Encoding.UTF8,"application/json");
            }
            foreach (var (key,value) in op.Headers ?? [])
            {
                if (key.Equals("Host",StringComparison.OrdinalIgnoreCase)) return new("Failed");
                if (!request.Headers.TryAddWithoutValidation(key,value))
                    request.Content?.Headers.TryAddWithoutValidation(key,value);
            }
            if (op.AuthType == "Bearer") request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",op.AuthValue);
            if (op.AuthType == "Basic") request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(op.AuthValue ?? "")));
            if (op.AuthType == "API Key" && op.AuthValue?.Split(':',2) is [var header,var secret] &&
                !header.Equals("Host",StringComparison.OrdinalIgnoreCase))
                request.Headers.TryAddWithoutValidation(header,secret.Trim());
        }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException) { return new("Failed"); }
        try
        {
            using var response = await http.SendAsync(request,ct);
            activity?.SetTag("http.response.status_code",(int)response.StatusCode);
            if (!response.IsSuccessStatusCode)
                return new(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or
                    HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity ? "Failed" : "Unknown");
            if (string.IsNullOrWhiteSpace(op.SuccessPath) && string.IsNullOrWhiteSpace(op.ReferencePath)) return new("Accepted");
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            if (!string.IsNullOrWhiteSpace(op.SuccessPath))
            {
                var flag = Resolve(json.RootElement,op.SuccessPath);
                if (flag.ValueKind == JsonValueKind.False) return new("Failed");
                if (flag.ValueKind != JsonValueKind.True) return new("Unknown");
            }
            var reference = Resolve(json.RootElement,op.ReferencePath).ToString();
            return new("Accepted",reference.Length <= 200 ? reference : reference[..200]);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException) { return new("Unknown"); }
    }

    private static JsonNode? ReplaceStrings(JsonNode? node,Func<string,string> expand) => node switch
    {
        JsonObject obj => new JsonObject(obj.Select(x => KeyValuePair.Create(x.Key,ReplaceStrings(x.Value,expand)))),
        JsonArray arr => new JsonArray(arr.Select(x => ReplaceStrings(x,expand)).ToArray()),
        JsonValue value when value.TryGetValue<string>(out var str) => JsonValue.Create(expand(str)),
        _ => node?.DeepClone()
    };

    private static JsonElement Resolve(JsonElement current,string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return default;
        foreach (var part in path.TrimStart('$','.').Split('.',StringSplitOptions.RemoveEmptyEntries))
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(part,out current)) return default;
        return current;
    }
}
