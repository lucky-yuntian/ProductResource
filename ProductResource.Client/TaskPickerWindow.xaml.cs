using System.Windows;
using ProductResource.Contracts;

namespace ProductResource.Client;

public partial class TaskPickerWindow : Window
{
 public BatchTaskDto? Selected { get; private set; }
 public TaskPickerWindow(IEnumerable<BatchTaskDto> tasks){InitializeComponent();TasksGrid.ItemsSource=tasks;}
 private void SelectTask_Click(object sender,RoutedEventArgs e){Selected=TasksGrid.SelectedItem as BatchTaskDto;if(Selected is not null)DialogResult=true;}
}
