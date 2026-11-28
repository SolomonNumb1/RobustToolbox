using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using Robust.Shared.Log;
using Robust.Shared.Utility;

namespace Robust.Shared.ContentPack
{
    internal partial class ResourceManager
    {
        /// <summary>
        ///     Loads a zipped content pack into the VFS.
        /// </summary>
        sealed class PackLoader : IContentRoot
        {
            private readonly FileInfo? _pack;
            private readonly ISawmill _sawmill;
            private readonly Stream? _stream;
            private readonly Func<string, bool>? _filter;
            private ZipArchive _zip = default!;

            /// <summary>
            ///     Constructor.
            /// </summary>
            /// <param name="pack">The zip file to mount in the VFS.</param>
            /// <param name="sawmill">Sawmill to use for logging.</param>
            /// <param name="filter">Optional predicate to filter which files can be accessed.</param>
            public PackLoader(FileInfo pack, ISawmill sawmill, Func<string, bool>? filter = null)
            {
                _pack = pack;
                _sawmill = sawmill;
                _filter = filter;
            }

            public PackLoader(Stream stream, ISawmill sawmill, Func<string, bool>? filter = null)
            {
                _stream = stream;
                _sawmill = sawmill;
                _filter = filter;
            }

            /// <inheritdoc />
            public void Mount()
            {
                if (_pack != null)
                {
                    _sawmill.Info($"Loading ContentPack: {_pack.FullName}...");

                    _zip = ZipFile.OpenRead(_pack.FullName);
                }
                else
                {
                    // Stream constructor.
                    DebugTools.AssertNotNull(_stream);

                    _zip = new ZipArchive(_stream!, ZipArchiveMode.Read);
                }
            }

            /// <inheritdoc />
            public bool TryGetFile(ResPath relPath, [NotNullWhen(true)] out Stream? stream)
            {
                var pathStr = relPath.ToString();
                if (_filter != null && !_filter(pathStr))
                {
                    stream = null;
                    return false;
                }

                var entry = _zip.GetEntry(pathStr);

                if (entry == null)
                {
                    stream = null;
                    return false;
                }

                // this caches the deflated entry stream in memory
                // this way people can read the stream however many times they want to,
                // without the performance hit of deflating it every time.
                stream = new MemoryStream();
                lock (_zip)
                {
                    using var zipStream = entry.Open();
                    zipStream.CopyTo(stream);
                }

                stream.Position = 0;
                return true;
            }

            public bool FileExists(ResPath relPath)
            {
                var pathStr = relPath.ToString();
                if (_filter != null && !_filter(pathStr))
                    return false;

                return _zip.GetEntry(pathStr) != null;
            }

            /// <inheritdoc />
            public IEnumerable<ResPath> FindFiles(ResPath path)
            {
                var rootPath = path + "/";
                foreach (var entry in _zip.Entries)
                {
                    if (entry.Name == "")
                    {
                        // Dir node.
                        continue;
                    }

                    if (_filter != null && !_filter(entry.FullName))
                        continue;

                    if (entry.FullName.StartsWith(rootPath))
                    {
                        yield return new ResPath(entry.FullName).ToRelativePath();
                    }
                }
            }

            public IEnumerable<string> GetRelativeFilePaths()
            {
                foreach (var entry in _zip.Entries)
                {
                    if (entry.Name == "")
                    {
                        // Dir node.
                        continue;
                    }

                    if (_filter != null && !_filter(entry.FullName))
                        continue;

                    yield return new ResPath(entry.FullName).ToRootedPath().ToString();
                }
            }
        }
    }
}
