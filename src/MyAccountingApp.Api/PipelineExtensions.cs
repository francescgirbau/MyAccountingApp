using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.StaticFiles;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using Serilog;

namespace MyAccountingApp.Api;

public static class PipelineExtensions
{
    public static void UseApiPipeline(this WebApplication app)
    {
        app.UseSerilogRequestLogging();

        // CORS does not stop a foreign page from sending a POST without preflight, it only hides
        // the response: writes declaring another origin are rejected before reaching an endpoint.
        app.Use(async (context, next) =>
        {
            if (CrossOriginWritePolicy.IsForbidden(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = "Cross-origin requests cannot modify data." });
                return;
            }

            await next();
        });

        app.UseExceptionHandler(exceptionHandlerApp =>
        {
            exceptionHandlerApp.Run(async context =>
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/json";
                IExceptionHandlerPathFeature? exceptionHandlerPathFeature = context.Features.Get<IExceptionHandlerPathFeature>();
                Exception? error = exceptionHandlerPathFeature?.Error;
                if (error is DataFileUnreadableException unreadable)
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        error = $"The data file '{unreadable.FileName}' is unreadable. Your data has not been touched: check that file in the data folder.",
                        type = nameof(DataFileUnreadableException),
                        file = unreadable.FileName,
                    });
                    return;
                }

                await context.Response.WriteAsJsonAsync(new
                {
                    error = error?.Message ?? "An unexpected error occurred",
                    type = error?.GetType().Name,
                });
            });
        });

        // No CORS on purpose, in any environment: the Web calls the API on its own origin,
        // and an allowed foreign origin could read the data while the vault is unlocked.
        app.Use(async (context, next) =>
        {
            string path = context.Request.Path.Value ?? string.Empty;
            if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                if (!path.Equals("/api/health", StringComparison.OrdinalIgnoreCase) &&
                    !path.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase))
                {
                    IWebHostEnvironment? env = context.RequestServices.GetService<IWebHostEnvironment>();
                    if (env == null || !env.IsEnvironment("Testing"))
                    {
                        IVaultService? vault = context.RequestServices.GetService<IVaultService>();
                        if (vault != null && vault.IsInitialized && !vault.IsUnlocked)
                        {
                            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                            context.Response.ContentType = "application/json";
                            await context.Response.WriteAsJsonAsync(new { message = "Vault is locked. Please unlock." });
                            return;
                        }
                    }
                }
            }

            await next();
        });

        app.UseSwagger();
        app.UseSwaggerUI();

        // The UI comes from wwwroot in a published app (Docker copies the Web publish there) and, in
        // Development, from the Web project's static web assets, which are not on disk under wwwroot.
        if (app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists)
        {
            // A Debug build of the Web boots only if its symbol files are served too.
            FileExtensionContentTypeProvider contentTypes = new FileExtensionContentTypeProvider();
            contentTypes.Mappings[".pdb"] = "application/octet-stream";

            app.UseDefaultFiles();
            app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });
        }

        app.MapFallbackToFile("index.html");
    }
}
