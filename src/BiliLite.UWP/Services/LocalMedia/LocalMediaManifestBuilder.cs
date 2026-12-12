using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BiliLite.Models.LocalMedia;

namespace BiliLite.Services.LocalMedia
{
    /// <summary>
    /// 没有 bili-media.json 时，把文件夹里扫到的视频拼成一份最小清单。
    /// 一条视频一个条目、一个视频轨道；条目标题取文件名（不带扩展名），
    /// 条目身份直接用相对路径，重新扫描时同一个文件还是同一条。
    /// </summary>
    public static class LocalMediaManifestBuilder
    {
        public static LocalMediaManifest FromVideoPaths(string collectionId, string title, IEnumerable<string> videoPaths)
        {
            if (string.IsNullOrWhiteSpace(collectionId)) throw new ArgumentException("A collection id is required.", nameof(collectionId));
            if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("A collection title is required.", nameof(title));
            if (videoPaths == null) throw new ArgumentNullException(nameof(videoPaths));

            var paths = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in videoPaths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                var relative = NormalizeRelativePath(path);
                if (!LocalMediaValidator.IsVideoFile(relative)) continue;
                if (seen.Add(relative)) paths.Add(relative);
            }
            if (paths.Count == 0)
                throw new LocalMediaManifestException("No supported video files were found in the selected folder.");

            paths.Sort(StringComparer.OrdinalIgnoreCase);
            var items = new List<LocalMediaItem>(paths.Count);
            foreach (var relative in paths)
            {
                var fileName = Path.GetFileNameWithoutExtension(relative);
                items.Add(new LocalMediaItem()
                {
                    Id = relative,
                    Title = string.IsNullOrEmpty(fileName) ? relative : fileName,
                    VideoTracks = new List<LocalMediaTrack>()
                    {
                        new LocalMediaTrack()
                        {
                            Id = "video",
                            Path = relative,
                            Label = "原文件",
                            IsDefault = true,
                        },
                    },
                });
            }

            return new LocalMediaManifest()
            {
                SchemaVersion = 1,
                Id = collectionId,
                Title = title,
                Items = items,
            };
        }

        /// <summary>
        /// 视频路径在清单里统一用 '/' 分隔，并且必须留在集合根目录以内。
        /// </summary>
        public static string NormalizeRelativePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new LocalMediaManifestException("An auto-scanned path cannot be empty.");
            var value = path.Trim().Replace('\\', '/');
            if (value.StartsWith("/", StringComparison.Ordinal))
                throw new LocalMediaManifestException("An auto-scanned path must be relative: '" + path + "'.");
            while (value.StartsWith("./", StringComparison.Ordinal)) value = value.Substring(2);
            var segments = value.Split('/');
            if (segments.Length == 0 || segments.Any(segment =>
                segment.Length == 0 || segment == "." || segment == ".." || segment.IndexOf(':') >= 0))
                throw new LocalMediaManifestException("An auto-scanned path must stay beneath the collection root: '" + path + "'.");
            return value;
        }
    }
}
