//using PortPlanner.Web.Hubs;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Shared;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR.Hubs;

namespace PortPlanner.Web
{
    public class Startup
    {
        public IConfiguration Configuration { get; }

        public IWebHostEnvironment Env { get; set; }

        public Startup(IConfiguration configuration, IWebHostEnvironment env)
        {
            Env = env;
            Configuration = configuration;
        }

        public void ConfigureServices(IServiceCollection services)
        {
            services.Configure<AppSettings>(Configuration.GetSection("AppSettings"));

            services.AddDbContext<PortPlannerDbContext>(options =>
            {
                options.UseInMemoryDatabase(databaseName: "PortPlanner");
            });

            // SERVICES FOR AUTHENTICATION
            services.AddSession();
            services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
            {
                options.LoginPath = "/Login/Login";
                options.LogoutPath = "/Login/Logout";
                options.AccessDeniedPath = "/AccessoNegato/Index";
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    if (context.Request.Method == "POST" &&
                        context.Request.Path == "/Supervisore/Assenze/RegistraMalattia")
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return Task.CompletedTask;
                    }

                    context.Response.Redirect(context.RedirectUri);
                    return Task.CompletedTask;
                };
                options.Events.OnValidatePrincipal = AggiornaAccesso;
            });

            var builder = services.AddMvc()
                .AddViewLocalization(LanguageViewLocationExpanderFormat.Suffix)
                .AddDataAnnotationsLocalization(options =>
                {                        // Enable loading SharedResource for ModelLocalizer
                    options.DataAnnotationLocalizerProvider = (type, factory) =>
                        factory.Create(typeof(SharedResource));
                });

#if DEBUG
            builder.AddRazorRuntimeCompilation();
#endif

            services.Configure<RazorViewEngineOptions>(options =>
            {
                options.AreaViewLocationFormats.Clear();
                options.AreaViewLocationFormats.Add("/Areas/{2}/{1}/{0}.cshtml");
                options.AreaViewLocationFormats.Add("/Areas/{2}/Views/{1}/{0}.cshtml");
                options.AreaViewLocationFormats.Add("/Areas/{2}/Views/Shared/{0}.cshtml");
                options.AreaViewLocationFormats.Add("/Views/Shared/{0}.cshtml");

                options.ViewLocationFormats.Clear();
                options.ViewLocationFormats.Add("/Features/{1}/{0}.cshtml");
                options.ViewLocationFormats.Add("/Features/Views/{1}/{0}.cshtml");
                options.ViewLocationFormats.Add("/Features/Views/Shared/{0}.cshtml");
                options.ViewLocationFormats.Add("/Views/Shared/{0}.cshtml");
            });

            // SIGNALR FOR COLLABORATIVE PAGES
            services.AddSignalR();

            // CONTAINER FOR ALL EXTRA CUSTOM SERVICES
            Container.RegisterTypes(services);
        }

        // A ogni richiesta il cookie viene confrontato con i dati: capogruppo, team e nome possono essere cambiati
        // dopo il login. Se l'account non può più usare l'app, si esce.
        private static async Task AggiornaAccesso(CookieValidatePrincipalContext context)
        {
            var utente = Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
                ? await context.HttpContext.RequestServices.GetRequiredService<SharedService>().Query(new AccountCollegatoQuery(id))
                : null;

            if (utente == null)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            var aggiornato = PortPlannerClaims.CreaPrincipale(utente);
            if (Valori(aggiornato).SetEquals(Valori(context.Principal)))
                return;

            context.ReplacePrincipal(aggiornato);
            context.ShouldRenew = true;
        }

        private static HashSet<(string, string)> Valori(ClaimsPrincipal principale) =>
            principale.Claims.Select(c => (c.Type, c.Value)).ToHashSet();

        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            // Configure the HTTP request pipeline.
            if (!env.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");

                // Https redirection only in production
                app.UseHsts();
                app.UseHttpsRedirection();
            }

            // Localization support if you want to
            app.UseRequestLocalization(SupportedCultures.CultureNames);

            // I file statici vengono prima dell'autenticazione, così non leggono l'account dal database.
            var node_modules = new CompositePhysicalFileProvider(env.ContentRootPath, "node_modules");
            var areas = new CompositePhysicalFileProvider(env.ContentRootPath, "Areas");
            var compositeFp = new CustomCompositeFileProvider(env.WebRootFileProvider, node_modules, areas);
            env.WebRootFileProvider = compositeFp;
            app.UseStaticFiles();

            app.UseRouting();

            // Adding authentication to pipeline
            app.UseSession();
            app.UseAuthentication();
            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                // ROUTING PER HUB
                endpoints.MapHub<PortPlannerHub>("/templateHub");

                // Pagine dei profili: /Supervisore/Team, /Capogruppo/Avvisi...
                endpoints.MapControllerRoute("aree", "{area:exists}/{controller=Home}/{action=Index}");

                endpoints.MapControllerRoute("default", "{controller=Login}/{action=Login}");
            });

            // Dati di partenza della demo.
            using (var scope = app.ApplicationServices.CreateScope())
            {
                var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                DataGenerator.Initialize(contesto, Orologio.Oggi);
            }
        }
    }

    public static class SupportedCultures
    {
        public readonly static string[] CultureNames;
        public readonly static CultureInfo[] Cultures;

        static SupportedCultures()
        {
            CultureNames = new[] { "it-it" };
            Cultures = CultureNames.Select(c => new CultureInfo(c)).ToArray();

            //NB: attenzione nel progetto a settare correttamente <NeutralLanguage>it-IT</NeutralLanguage>
        }
    }
}
