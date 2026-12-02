using Avalonia.Controls;
using Avalonia.Data;
using SmartCommander.ViewModels;

namespace SmartCommander.Views
{
    // The cell shows the name without the extension (that has its own column), while the edit
    // box, bound through the column's Binding, edits the full name so the extension can change.
    public class FileNameColumn : DataGridTextColumn
    {
        protected override Control GenerateElement(DataGridCell cell, object dataItem)
        {
            var element = base.GenerateElement(cell, dataItem);
            if (element is TextBlock textBlock)
            {
                textBlock.Bind(TextBlock.TextProperty, new Binding(nameof(FileViewModel.Name)));
            }
            return element;
        }
    }
}
