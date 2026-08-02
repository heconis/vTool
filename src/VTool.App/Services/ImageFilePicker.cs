using Microsoft.Win32;

namespace VTool.App.Services;

public interface IImageFilePicker
{
    string? PickImage();
}

public sealed class ImageFilePicker : IImageFilePicker
{
    public string? PickImage()
    {
        var dialog = new OpenFileDialog
        {
            Title = "キャラクター画像を選ぶ",
            Filter = "画像ファイル|*.png;*.jpg;*.jpeg;*.gif|PNG画像|*.png|JPEG画像|*.jpg;*.jpeg|GIF画像|*.gif",
            CheckFileExists = true,
            Multiselect = false,
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
