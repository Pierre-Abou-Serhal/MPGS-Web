using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.OpenApi.Models;
using MPGSAPI.Contracts;
using MPGSAPI.Gateway;

var builder = WebApplication.CreateBuilder(args);

// Options
builder.Services.Configure<GatewayOptions>(builder.Configuration.GetSection("Gateway"));

// HttpClient
builder.Services.AddHttpClient<IGatewayClient, GatewayClient>();

// Cors
builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy",
        cors =>
        {
            cors.AllowAnyOrigin()
                .AllowAnyMethod()
                .AllowAnyHeader();
        });
});

// 🔹 Swagger services
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "YourProject API",
        Version = "v1",
        Description = "Gateway API that forwards CreateSession to the upstream provider."
    });

    // Include XML comments (if enabled in csproj)
    var xml = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = System.IO.Path.Combine(AppContext.BaseDirectory, xml);
    if (System.IO.File.Exists(xmlPath))
    {
        c.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    }

    // (Optional) Define Basic Auth scheme in case you later secure YOUR endpoint
    c.AddSecurityDefinition("basic", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "basic",
        In = ParameterLocation.Header,
        Description = "Basic auth (enter your API credentials)."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme{ Reference = new OpenApiReference{ Type = ReferenceType.SecurityScheme, Id = "basic" } },
            Array.Empty<string>()
        }
    });
    c.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());
});

var app = builder.Build();
app.UseCors("CorsPolicy");

// Serve static files
app.UseStaticFiles();      // serves files under wwwroot
app.UseDefaultFiles();     // serves index.html for / if present (optional)

// 🔹 Swagger middleware
// Expose Swagger everywhere; switch to IsDevelopment() if you prefer dev-only.

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "YourProject API v1");
    c.RoutePrefix = "swagger"; // UI at /swagger
});

// Endpoint
app.MapGet("/demo", () => Results.Redirect("/3ds-demo/index.html"));

// Endpoint
app.MapGet("/demo-hosted-session", () => Results.Redirect("/3ds-demo/index-hosted-session.html"));

app.MapPost("/api/session", async Task<Results<Ok<CreateSessionResponse>, BadRequest<string>>> (
        CreateSessionRequest request,
        IGatewayClient client,
        HttpContext http,
        CancellationToken ct) =>
    {
        if (request?.Session is null || request.Session.AuthenticationLimit <= 0)
            return TypedResults.BadRequest("Invalid request: 'session.authenticationLimit' must be > 0.");

        try
        {
            var result = await client.CreateSessionAsync(request, ct);
            
            return TypedResults.Ok(result);
        }
        catch (HttpRequestException ex)
        {
            return TypedResults.BadRequest($"CreateSession failed: {ex.Message}");
        }
    })
    .WithName("CreateSession");

app.MapPut("/api/rest/version/{version}/merchant/{merchantId}/session/{session}",
        async (string version,
            string merchantId,
            string session,
            JsonDocument body,
            IGatewayClient client,
            CancellationToken ct) =>
        {
            // Optionally validate version/merchant vs config here if you want to restrict.
            try
            {
                var resultDoc = await client.PutToSessionAsync(session, body, version, merchantId, ct);

                // Return upstream JSON as-is
                return Results.Content(resultDoc.RootElement.GetRawText(), "application/json");
            }
            catch (HttpRequestException ex)
            {
                return Results.BadRequest($"Upstream call failed: {ex.Message}");
            }
        })
    .WithName("PutSessionAction");

app.MapPut("/api/rest/version/{version}/merchant/{merchantId}/order/{orderId}/transaction/{transactionId}",
        async (string version,
            string merchantId,
            string orderId,
            string transactionId,
            JsonDocument body,
            IGatewayClient client,
            CancellationToken ct) =>
        {
            try
            {
                var resultDoc =
                    await client.PutOrderTransactionAsync(orderId, transactionId, body, version, merchantId, ct);
                return Results.Content(resultDoc.RootElement.GetRawText(), "application/json");
            }
            catch (HttpRequestException ex)
            {
                return Results.BadRequest($"Upstream call failed: {ex.Message}");
            }
        })
    .WithName("InitiateAuthentication");

app.MapGet("/form/version/{version}/merchant/{merchantId}/session/{sessionId}/ip/",
        async (string version,
            string merchantId,
            string sessionId,
            IGatewayClient client,
            CancellationToken ct) =>
        {
            try
            {
                var ip = await client.GetSessionIpAsync(sessionId, version, merchantId, ct);
                // Return as text/plain to match the expected shape
                return Results.Text(ip, "text/plain");
            }
            catch (HttpRequestException ex)
            {
                return Results.BadRequest($"Upstream call failed: {ex.Message}");
            }
        })
    .WithName("GetSessionIp");

// POST /3dsreceipt
app.MapPost("/3ds/acs-callback/{sessionId}", 
        async (String sessionId,
                HttpRequest req, 
                IGatewayClient client, 
                CancellationToken ct) =>
    {
        var form = await req.ReadFormAsync();

        var orderId = form["order.id"].ToString();
        var txId = form["transaction.id"].ToString() + "1";
        var reco = form["response.gatewayRecommendation"].ToString();
        var result = form["result"].ToString();

        var cipher = form["encryptedData.ciphertext"].ToString();
        var nonce = form["encryptedData.nonce"].ToString();
        var tag = form["encryptedData.tag"].ToString();

        // Call AFT 
        JsonDocument doc = JsonSerializer.SerializeToDocument(new
        {
            apiOperation = "PAY",
            session = new { id = sessionId }
        });
        
        var resultDoc =
            await client.PutOrderTransactionAsync(orderId, txId, doc, "100", "TEST002M7023", ct);

        Console.WriteLine(resultDoc.RootElement.GetRawText());
        
        // Return a tiny HTML page back into the iframe (target="challengeFrame")
        String jsTimeoutFunction = "setTimeout(function(){ try{{ window.top.location.href = '/demo'; }}catch(e){{ window.location.href = '/demo'; }} }, 5000);";
        String html = $@"<!doctype html>
<html><head><meta charset=""utf-8""><title>3DS Callback</title>
<style>
  body{{font-family:system-ui;margin:12px;color:#111}}small{{color:#666}}
  .btn{{display:inline-block;margin-top:12px;padding:10px 14px;border-radius:10px;
       background:#111827;color:#fff;text-decoration:none}}
  .btn:focus{{outline:2px solid #6366f1;outline-offset:2px}}
</style>
</head><body>
  <div>Received 3DS form: <b>{System.Net.WebUtility.HtmlEncode(result)}</b> · 
      Order <b>{System.Net.WebUtility.HtmlEncode(orderId)}</b> · 
      Tx <b>{System.Net.WebUtility.HtmlEncode(txId)}</b></div>
  <small>Gateway recommendation: {System.Net.WebUtility.HtmlEncode(reco)}</small>

  <!-- Preferred: escape iframe by targeting the top window -->
  <div><a class=""btn"" href=""/demo"" target=""_top"">← Back to Home</a></div>

  <!-- Optional JS fallback if you prefer a <button> -->
  <script>
    //If you want to auto-redirect after a short delay, uncomment:
    // {jsTimeoutFunction}
  </script>
</body></html>";

        return Results.Content(html, "text/html");
    })
    .WithName("ThreeDSAcsCallback");

app.Run();