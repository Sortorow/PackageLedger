using System.Windows;
using PackageLedger.Core;

namespace PackageLedger.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel view_model =
        new(new SnapshotStore(SnapshotStore.getDefaultDirectory()), new SnapshotRecorder(new ProcessToolRunner()));

    public MainWindow()
    {
        InitializeComponent();
        DataContext = view_model;
        Loaded += async (_, _) => await view_model.initializeAsync();
        Closed += (_, _) => view_model.Dispose();
    }
}
