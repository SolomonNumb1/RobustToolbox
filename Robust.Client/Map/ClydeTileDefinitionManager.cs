using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Robust.Client.Map
{
    internal sealed partial class ClydeTileDefinitionManager : TileDefinitionManager, IClydeTileDefinitionManager, IPostInjectInit
    {
        [Dependency] private IPrototypeManager _protoManager = default!;
        [Dependency] private IReloadManager _reload = default!;
        [Dependency] private IResourceManager _manager = default!;
        [Dependency] private ILogManager _logManager = default!;

        private ISawmill _sawmill = default!;

        private Texture? _tileTextureAtlas;

        public Texture TileTextureAtlas => _tileTextureAtlas ?? Texture.Transparent;

        private FrozenDictionary<(int Id, Direction Direction), Box2[]> _tileRegions = FrozenDictionary<(int Id, Direction Direction), Box2[]>.Empty;

        public Box2 ErrorTileRegion { get; private set; }

        /// <inheritdoc />
        public Box2[]? TileAtlasRegion(Tile tile)
        {
            return TileAtlasRegion(tile.TypeId);
        }

        /// <inheritdoc />
        public Box2[]? TileAtlasRegion(int tileType)
        {
            return TileAtlasRegion(tileType, Direction.Invalid);
        }

        /// <inheritdoc />
        public Box2[]? TileAtlasRegion(int tileType, Direction direction)
        {
            // ReSharper disable once CanSimplifyDictionaryTryGetValueWithGetValueOrDefault
            if (_tileRegions.TryGetValue((tileType, direction), out var region))
            {
                return region;
            }

            return null;
        }

        public override void Initialize()
        {
            base.Initialize();

            _protoManager.PrototypesReloaded += OnProtoReload;

            _reload.Register("/Textures/Tiles", "*.png");
            _reload.OnChanged += OnReload;

            _genTextureAtlas();
        }

        private void OnProtoReload(PrototypesReloadedEventArgs obj)
        {
            if (!obj.WasModified<ITileDefinition>())
                return;

            _genTextureAtlas();
        }

        private void OnReload(ResPath obj)
        {
            if (obj.Extension != "png")
                return;

            if (!obj.TryRelativeTo(new ResPath("/Textures/Tiles"), out _))
                return;

            _genTextureAtlas();
        }

        internal void _genTextureAtlas()
        {
            var sw = RStopwatch.StartNew();
            var tileRegs = new Dictionary<(int Id, Direction Direction), Box2[]>();
            _tileTextureAtlas = null;

            var defList = TileDefs.Where(t => t.Sprite != null).ToList();

            // If there are no tile definitions, we do nothing.
            if (defList.Count <= 0)
                return;

            const int tileSize = EyeManager.PixelsPerMeter;

            var tileCount = defList.Select(x => x.Variants + x.EdgeSprites.Count).Sum() + 1;

            var dimensionX = (int)Math.Ceiling(Math.Sqrt(tileCount));
            var dimensionY = (int)Math.Ceiling((float)tileCount / dimensionX);

            var imgWidth = dimensionX * tileSize;
            var imgHeight = dimensionY * tileSize;
            var sheet = new Image<Rgba32>(imgWidth, imgHeight);
            var w = (float)sheet.Width;
            var h = (float)sheet.Height;

            Image<Rgba32> errorImage;
            if (_manager.TryContentFileRead("/Textures/noTile.png", out var errStream))
            {
                using (errStream)
                {
                    errorImage = Image.Load<Rgba32>(errStream);
                }
            }
            else
            {
                errorImage = new Image<Rgba32>(tileSize, tileSize);
                for (var y = 0; y < tileSize; y++)
                {
                    for (var x = 0; x < tileSize; x++)
                    {
                        errorImage[x, y] = ((x / 8) + (y / 8)) % 2 == 0 ? new Rgba32(255, 0, 255, 255) : new Rgba32(0, 0, 0, 255);
                    }
                }
            }

            ErrorTileRegion = Box2.FromDimensions(
                0, (h - EyeManager.PixelsPerMeter) / h,
                tileSize / w, tileSize / h);

            errorImage.Blit(new UIBox2i(0, 0, tileSize, tileSize), sheet, Vector2i.Zero);

            if (imgWidth >= 2048 || imgHeight >= 2048)
            {
                _sawmill.Warning($"Tile texture atlas is ({imgWidth} x {imgHeight}), larger than 2048 x 2048. If you really need {tileCount} tiles, file an issue on RobustToolbox.");
            }

            var column = 1;
            var row = 0;

            foreach (var def in defList)
            {
                var path = def.Sprite!.Value;
                Image<Rgba32>? image = null;

                if (_manager.TryContentFileRead(path, out var stream))
                {
                    try
                    {
                        using (stream)
                        {
                            image = Image.Load<Rgba32>(stream);
                        }
                    }
                    catch (Exception e)
                    {
                        _sawmill.Error($"Failed to decode tile texture '{path}' for '{def.ID}': {e.Message}");
                        image = null;
                    }
                }
                else
                {
                    _sawmill.Error($"Tile '{def.ID}' references texture '{path}', but it does not exist in VFS! Using fallback.");
                }

                if (image == null || image.Width != (tileSize * def.Variants) || image.Height != tileSize)
                {
                    if (image != null)
                    {
                        _sawmill.Error($"Tile '{def.ID}' texture '{path}' has invalid dimensions {image.Width}x{image.Height}, expected {tileSize * def.Variants}x{tileSize}! Using fallback.");
                        image.Dispose();
                    }

                    image = new Image<Rgba32>(tileSize * def.Variants, tileSize);
                    for (var v = 0; v < def.Variants; v++)
                    {
                        errorImage.Blit(new UIBox2i(0, 0, tileSize, tileSize), image, new Vector2i(v * tileSize, 0));
                    }
                }

                var regionList = new Box2[def.Variants];

                for (var j = 0; j < def.Variants; j++)
                {
                    var point = new Vector2i(column * tileSize, row * tileSize);

                    var box = new UIBox2i(0, 0, tileSize, tileSize).Translated(new Vector2i(j * tileSize, 0));
                    image.Blit(box, sheet, point);

                    regionList[j] = Box2.FromDimensions(
                        point.X / w, (h - point.Y - EyeManager.PixelsPerMeter) / h,
                        tileSize / w, tileSize / h);
                    BumpColumn(ref row, ref column, dimensionX);
                }

                image.Dispose();

                tileRegs.Add((def.TileId, Direction.Invalid), regionList);

                if (def.EdgeSprites.Count <= 0)
                    continue;

                foreach (var direction in DirectionExtensions.AllDirections)
                {
                    if (!def.EdgeSprites.TryGetValue(direction, out var edge))
                        continue;

                    Image<Rgba32>? edgeImage = null;
                    if (_manager.TryContentFileRead(edge, out var edgeStream))
                    {
                        try
                        {
                            using (edgeStream)
                            {
                                edgeImage = Image.Load<Rgba32>(edgeStream);
                            }
                        }
                        catch (Exception e)
                        {
                            _sawmill.Error($"Failed to decode tile edge texture '{edge}' for '{def.ID}': {e.Message}");
                            edgeImage = null;
                        }
                    }
                    else
                    {
                        _sawmill.Warning($"Tile '{def.ID}' edge texture '{edge}' does not exist in VFS! Skipping.");
                    }

                    if (edgeImage == null)
                        continue;

                    if (edgeImage.Width != tileSize || edgeImage.Height != tileSize)
                    {
                        _sawmill.Warning($"Tile '{def.ID}' edge texture '{edge}' has invalid dimensions {edgeImage.Width}x{edgeImage.Height}, expected {tileSize}x{tileSize}! Skipping.");
                        edgeImage.Dispose();
                        continue;
                    }

                    Angle angle = Angle.Zero;

                    switch (direction)
                    {
                        case Direction.SouthEast:
                            break;
                        case Direction.NorthEast:
                            angle = new Angle(MathF.PI / 2f);
                            break;
                        case Direction.NorthWest:
                            angle = new Angle(MathF.PI);
                            break;
                        case Direction.SouthWest:
                            angle = new Angle(MathF.PI * 1.5f);
                            break;
                        case Direction.South:
                            break;
                        case Direction.East:
                            angle = new Angle(MathF.PI / 2f);
                            break;
                        case Direction.North:
                            angle = new Angle(MathF.PI);
                            break;
                        case Direction.West:
                            angle = new Angle(MathF.PI * 1.5f);
                            break;
                    }

                    if (angle != Angle.Zero)
                    {
                        edgeImage.Mutate(o => o.Rotate((float)-angle.Degrees));
                    }

                    var point = new Vector2i(column * tileSize, row * tileSize);
                    var box = new UIBox2i(0, 0, tileSize, tileSize);
                    edgeImage.Blit(box, sheet, point);
                    edgeImage.Dispose();

                    var edgeList = new Box2[1];
                    edgeList[0] = Box2.FromDimensions(
                        point.X / w, (h - point.Y - EyeManager.PixelsPerMeter) / h,
                        tileSize / w, tileSize / h);

                    tileRegs.Add((def.TileId, direction), edgeList);
                    BumpColumn(ref row, ref column, dimensionX);
                }
            }

            errorImage.Dispose();

            _tileRegions = tileRegs.ToFrozenDictionary();
            _tileTextureAtlas = Texture.LoadFromImage(sheet, "Tile Atlas");
            _sawmill.Debug($"Tile atlas took {sw.Elapsed} to build");
        }

        private void BumpColumn(ref int row, ref int column, int dimensionX)
        {
            column++;

            if (column >= dimensionX)
            {
                column = 0;
                row++;
            }
        }

        void IPostInjectInit.PostInject()
        {
            _sawmill = _logManager.GetSawmill("clyde");
        }
    }

    public sealed partial class ReloadTileTexturesCommand : LocalizedCommands
    {
        [Dependency] private ClydeTileDefinitionManager _tile = default!;

        public override string Command => "reloadtiletextures";

        public override void Execute(IConsoleShell shell, string argStr, string[] args)
        {
            _tile._genTextureAtlas();
        }
    }
}

