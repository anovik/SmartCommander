using Avalonia.Threading;
using ReactiveUI;
using Serilog;
using SmartCommander.Assets;
using SmartCommander.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SmartCommander.ViewModels
{
    public class FileViewModel : ViewModelBase
    {
        private string _name = "";
        private string _diskFullName = "";
        // Set only by CreateAsync; null for the ".." entry and other sync-constructed
        // instances, which the DataGrid never lets the user rename.
        private IFileSystemService? _fs;
        public static readonly List<string> ImageExtensions = ["jpg", "jpeg", "jpe", "bmp", "tiff", "gif", "png"];
        public static readonly List<string> VideoExtensions = ["mp4", "mov", "avi", "wmv"];
        public static readonly List<string> ArchiveExtensions = ["zip", "rar", "7z"];
        public static readonly List<string> DocumentExtensions = ["doc", "docx", "txt", "xlsx", "xls", "pdf"];
        public FileViewModel()
        {

        }

        public FileViewModel(string fullName, bool isFolder)
        {
            FullName = fullName;
            _diskFullName = fullName;
            IsFolder = isFolder;
            if (isFolder)
            {
                _name = Path.GetFileName(fullName);
                Extension = "";
                Size = Resources.Folder;
                DateCreated = File.GetCreationTime(fullName);
                ImageSource = "Assets/folder.png";
            }
            else
            {
                if (string.IsNullOrEmpty(Path.GetFileNameWithoutExtension(fullName)))
                {
                    _name = Path.GetFileName(fullName);
                    Extension = "";
                }
                else
                {
                    _name = Path.GetFileNameWithoutExtension(fullName);
                    Extension = Path.GetExtension(fullName).TrimStart('.');
                }
                Size = new FileInfo(fullName).Length.ToString();
                DateCreated = File.GetCreationTime(fullName);
                if (ImageExtensions.Contains(Extension.ToLower()))
                {
                    ImageSource = "Assets/image.png";
                }
                else if (VideoExtensions.Contains(Extension.ToLower()))
                {
                    ImageSource = "Assets/video.png";
                }
                else if (ArchiveExtensions.Contains(Extension.ToLower()))
                {
                    ImageSource = "Assets/archive.png";
                }
                else if (DocumentExtensions.Contains(Extension.ToLower()))
                {
                    ImageSource = "Assets/document.png";
                }
                else
                {
                    ImageSource = "Assets/file.png";
                }
            }
        }
        public string FullName { get; set; } = "";
        public string Name => _name;

        // The in-place rename edits the full name, so the extension can be changed too.
        public string EditName
        {
            get
            {
                return CombineNameAndExtension(_name, Extension);
            }
            set
            {
                // A path separator would move the item to another folder instead of renaming it.
                if (string.IsNullOrEmpty(value) || value == EditName ||
                    value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    return;
                }

                var oldName = _name;
                var oldExtension = Extension;
                var oldFullName = _diskFullName;
                var destination = RemotePath.CombineChild(Path.GetDirectoryName(oldFullName) ?? "", value);

                // Optimistic update so the DataGrid reflects the new name immediately
                if (IsFolder)
                {
                    SetNameAndExtension(value, "", destination);
                }
                else
                {
                    var (name, extension) = ParseNameAndExtension(value);
                    SetNameAndExtension(name, extension, destination);
                }

                _ = RenameOnDiskAsync(oldName, oldExtension, oldFullName, destination);
            }
        }

        private void SetNameAndExtension(string name, string extension, string fullName)
        {
            _name = name;
            Extension = extension;
            FullName = fullName;
            if (!IsFolder)
            {
                ImageSource = SelectIconSource(extension);
            }
            this.RaisePropertyChanged(nameof(Name));
            this.RaisePropertyChanged(nameof(EditName));
            this.RaisePropertyChanged(nameof(Extension));
            this.RaisePropertyChanged(nameof(DisplayExtension));
            this.RaisePropertyChanged(nameof(FullName));
            this.RaisePropertyChanged(nameof(ImageSource));
        }

        private async Task RenameOnDiskAsync(string oldName, string oldExtension, string oldFullName, string destination)
        {
            try
            {
                await _fs!.RenameAsync(oldFullName, destination, IsFolder);
                _diskFullName = destination;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Rename failed: {FullName}", oldFullName);
                _diskFullName = oldFullName;
                await Dispatcher.UIThread.InvokeAsync(() => SetNameAndExtension(oldName, oldExtension, oldFullName));
            }
        }

        // Set by the View while the Name cell is being edited: the edit box already shows the
        // extension, so the Extension column is blanked to avoid showing it twice.
        public bool IsEditingName
        {
            get
            {
                return _isEditingName;
            }
            set
            {
                this.RaiseAndSetIfChanged(ref _isEditingName, value);
                this.RaisePropertyChanged(nameof(DisplayExtension));
            }
        }
        private bool _isEditingName;

        public string DisplayExtension => _isEditingName ? "" : Extension;

        public string Extension { get; set; } = "";
        public string Size { get; set; } = "";
        public DateTime DateCreated { get; set; }
        public bool IsFolder { get; set; }

        public string? ImageSource { get; set; }

        // Preferred factory for normal file/folder entries — uses IFileSystemService for metadata
        // so no sync I/O on the calling thread. Call from a background thread (e.g. inside Task.Run).
        public static async Task<FileViewModel> CreateAsync(string fullName, bool isFolder, IFileSystemService fs)
        {
            var vm = new FileViewModel
            {
                FullName = fullName,
                _diskFullName = fullName,
                IsFolder = isFolder,
                _fs = fs,
            };

            if (isFolder)
            {
                vm._name = Path.GetFileName(fullName);
                vm.Extension = "";
                vm.Size = Resources.Folder;
                vm.DateCreated = await fs.GetCreationTimeAsync(fullName);
                vm.ImageSource = "Assets/folder.png";
            }
            else
            {
                (vm._name, vm.Extension) = ParseNameAndExtension(fullName);
                vm.Size = (await fs.GetFileSizeAsync(fullName)).ToString();
                vm.DateCreated = await fs.GetCreationTimeAsync(fullName);
                vm.ImageSource = SelectIconSource(vm.Extension);
            }

            return vm;
        }

        // Extracted for unit testing — pure path logic, no I/O.
        internal static (string Name, string Extension) ParseNameAndExtension(string fullName)
        {
            if (string.IsNullOrEmpty(Path.GetFileNameWithoutExtension(fullName)))
            {
                return (Path.GetFileName(fullName), "");
            }
            return (Path.GetFileNameWithoutExtension(fullName), Path.GetExtension(fullName).TrimStart('.'));
        }

        // Inverse of ParseNameAndExtension, for the edit box.
        internal static string CombineNameAndExtension(string name, string extension)
        {
            return string.IsNullOrEmpty(extension) ? name : name + "." + extension;
        }

        // Extracted for unit testing — pure extension-to-icon mapping.
        internal static string SelectIconSource(string extension)
        {
            var ext = extension.ToLower();
            if (ImageExtensions.Contains(ext)) { return "Assets/image.png"; }
            if (VideoExtensions.Contains(ext)) { return "Assets/video.png"; }
            if (ArchiveExtensions.Contains(ext)) { return "Assets/archive.png"; }
            if (DocumentExtensions.Contains(ext)) { return "Assets/document.png"; }
            return "Assets/file.png";
        }
    }
}
