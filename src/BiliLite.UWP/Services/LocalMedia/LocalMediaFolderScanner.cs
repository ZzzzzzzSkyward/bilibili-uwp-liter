using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.Storage;

namespace BiliLite.Services.LocalMedia
{
    /// <summary>
    /// 只读扫描：递归列出文件夹里受支持的视频，返回用 '/' 分隔的相对路径。
    /// 不写 bili-media.json，也不改用户文件夹；重新打开时再扫一遍即可。
    /// </summary>
    public static class LocalMediaFolderScanner
    {
        private const int MaxDepth = 64;

        public static async Task<IReadOnlyList<string>> FindVideoPathsAsync(StorageFolder root)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            var paths = new List<string>();
            await CollectAsync(root, "", 0, paths);
            paths.Sort(StringComparer.OrdinalIgnoreCase);
            return paths;
        }

        private static async Task CollectAsync(StorageFolder folder, string prefix, int depth, List<string> paths)
        {
            if (depth > MaxDepth) return;

            foreach (var file in await folder.GetFilesAsync())
            {
                if (LocalMediaValidator.IsVideoFile(file.Name))
                    paths.Add(prefix + file.Name);
            }

            foreach (var child in await folder.GetFoldersAsync())
            {
                try
                {
                    await CollectAsync(child, prefix + child.Name + "/", depth + 1, paths);
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException ||
                    exception is System.IO.FileNotFoundException ||
                    exception is System.IO.DirectoryNotFoundException)
                {
                    // 子目录不可读时跳过它，根目录里能读到的视频仍然可以播放。
                }
            }
        }
    }
}
