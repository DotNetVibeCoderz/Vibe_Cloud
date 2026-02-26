using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using IDCHExplorer.Data;
using IDCHExplorer.Services;

namespace IDCHExplorer;

public partial class MainWindow : Window
{
    public IServiceProvider Services { get; }

    public MainWindow()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddWpfBlazorWebView();
        serviceCollection.AddDbContext<AppDbContext>();
        serviceCollection.AddHttpClient();
        serviceCollection.AddScoped<IdchService>();
        
        Services = serviceCollection.BuildServiceProvider();

        // Ensure database exists
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.EnsureCreated();
        }

        InitializeComponent();
    }
}
