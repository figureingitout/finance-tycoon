using System;
using System.Collections.Generic;
using Tycoon.Screens;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tycoon.App
{
    /// <summary>
    /// Draws a walk into a picture of its own, afresh for every frame. The buildings are real models, so only what is on the screen is drawn, and
    /// those far away without their small parts. What stands still throws shadows, which are drawn again every few steps.
    /// </summary>
    public sealed class WalkPainter : IDisposable
    {
        /// <summary>The passes of WalkCity.shader and WalkThings.shader.</summary>
        private const int Walls = 0, OpenWalls = 1, DeepWalls = 2, Solid = 0, Cloth = 1, Leafy = 2, Ground = 3, Dome = 4, Soft = 5, Plain = 6, DeepSolid = 7, DeepLeafy = 8, Sea = 9, Pasture = 10, Grassy = 11, Furry = 12;

        /// <summary>The passes of WalkLens.shader.</summary>
        private const int Shade = 0, Softer = 1, Bright = 2, Smaller = 3, Larger = 4, Together = 5;

        /// <summary>So many trees or cars are drawn at once. The same as in the shader.</summary>
        private const int Copies = 12;

        /// <summary>In meters: how far one sees buildings, trees and cars, and from where on they lose their small parts, plus a part of their height.</summary>
        private const float SeesTo = 235, SeesToOnLand = 310, TreesTo = 130, CarsTo = 110, PeopleTo = 75, AnimalsTo = 155, FurTo = 18, GrassTo = 25, FacesTo = 9, Detailed = 62, DetailedHigh = 0.3f;

        /// <summary>In meters around the player: where there are shadows, and after how many steps they are drawn again.</summary>
        private const float Shaded = 62, ShadedInside = 26, Redrawn = 9, RedrawnRiding = 15;

        /// <summary>For what shines: the street around the player in four pictures of so many dots, drawn again after so many meters. The new ones come up within so many steps.</summary>
        private const int RoundDots = 192, RoundSteps = 24;
        private const float RoundRedrawn = 7, RoundRedrawnRiding = 18, RoundSees = 150; // Somebody who rides gets ahead so fast that it would all be drawn several times a second.

        /// <summary>How often the light that spills over is made half as large.</summary>
        private const int Spills = 4;
        private const int SunDots = 2048;

        private const int LooksAtMost = 256;
        private const MeshUpdateFlags Unchecked = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.SNorm16, 4), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        };

        private static readonly uint[] CarPaints = { 0x15171a, 0xc9ccce, 0x8b9198, 0x22364f, 0x5c1f22, 0xe4e3df, 0x4a5157, 0x7c1518, 0x24382f };

        private static readonly int Eye = Shader.PropertyToID("_Eye"), Clear = Shader.PropertyToID("_Clear"), Gone = Shader.PropertyToID("_Gone"), Clears = Shader.PropertyToID("_Clears"), SunAcross = Shader.PropertyToID("_SunAcross"), SunUp = Shader.PropertyToID("_SunUp"), SunDeep = Shader.PropertyToID("_SunDeep"),
            SunDepths = Shader.PropertyToID("_SunDepths"), SunSide = Shader.PropertyToID("_SunSide"), Spots = Shader.PropertyToID("_Spots"), Leaves = Shader.PropertyToID("_Leaves"), Coats = Shader.PropertyToID("_Coats"), Flat = Shader.PropertyToID("_Flat"),
            Where = Shader.PropertyToID("_Where"), Sizes = Shader.PropertyToID("_Sizes"), Paints = Shader.PropertyToID("_Paints"), Joints = Shader.PropertyToID("_Joints"), Prints = Shader.PropertyToID("_Prints"), Sunny = Shader.PropertyToID("_Sunny"), Clothes = Shader.PropertyToID("_Clothes"), Air = Shader.PropertyToID("_Air"), AirSize = Shader.PropertyToID("_AirSize"),
            RoundNow = Shader.PropertyToID("_RoundNow"), RoundBefore = Shader.PropertyToID("_RoundBefore"), RoundMix = Shader.PropertyToID("_RoundMix"),
            Light = Shader.PropertyToID("_Light"), From = Shader.PropertyToID("_From"), ShadeAt = Shader.PropertyToID("_Shade"), Spill = Shader.PropertyToID("_Spill"), Dot = Shader.PropertyToID("_Dot"), Lens = Shader.PropertyToID("_Lens"), Glow = Shader.PropertyToID("_Glow"), GlowWay = Shader.PropertyToID("_GlowWay"), GlowSize = Shader.PropertyToID("_GlowSize"),
            Seconds = Shader.PropertyToID("_Seconds"), MirrorLow = Shader.PropertyToID("_MirrorLow"), MirrorHigh = Shader.PropertyToID("_MirrorHigh"), MirrorColor = Shader.PropertyToID("_MirrorColor"),
            Worn = Shader.PropertyToID("_Worn"), Soil = Shader.PropertyToID("_Soil"), Legs = Shader.PropertyToID("_Legs"), Poses = Shader.PropertyToID("_Poses");

        private readonly struct Seen
        {
            public readonly float Far, Back;
            public readonly WalkThing Thing;
            public readonly Matrix4x4 Place;

            public Seen(float far, float back, WalkThing thing, Matrix4x4 place)
            {
                Far = far;
                Back = back;
                Thing = thing;
                Place = place;
            }
        }

        private readonly Material _city = Make("WalkCity"), _things = Make("WalkThings"), _lens = Make("WalkLens"), _room = Make("WalkRoom");
        private readonly CommandBuffer _commands = new CommandBuffer { name = "Walk" };
        private readonly Dictionary<WalkModel, Mesh> _meshes = new Dictionary<WalkModel, Mesh>();
        private readonly Mesh _trunk = MeshOf(WalkShapes.Trunk(), Copies), _dome = MakeDome(), _sheet = MakeSheet();
        /// <summary>What stands in the windows of the dealers that are on the screen, and where their block begins.</summary>
        private readonly List<(WalkRide Ride, float Left, float Near)> _forSale = new List<(WalkRide, float, float)>();
        private readonly Dictionary<WalkRideKind, Mesh> _rides = new Dictionary<WalkRideKind, Mesh>();
        private readonly Mesh[] _crowns = new Mesh[WalkShapes.Trees], _people = new Mesh[WalkPeople.Kinds], _distant = new Mesh[WalkPeople.Kinds], _near = new Mesh[WalkShapes.Cars], _far = new Mesh[WalkShapes.Cars];
        private readonly WalkPeople _bodies;
        private readonly WalkBikes _bikes;

        /// <summary>For ranch land, made when somebody goes there: every kind of animal from near and from far, and a piece of grass. One near by is drawn a few times at once, and one far away many times.</summary>
        private readonly WalkAnimals _animals;
        private readonly Mesh?[] _furry = new Mesh?[2 * WalkAnimals.Looks.Length];
        private Mesh? _grass;
        private Texture2D? _worn;
        private const int FurryCopies = 4;
        private readonly Vector4[] _poses = new Vector4[Copies], _legs = new Vector4[2], _soil = new Vector4[7];
        private readonly Texture2D _spots, _leaves;
        private readonly Vector4[] _coats = new Vector4[4];
        private readonly List<Seen> _seen = new List<Seen>();
        private readonly List<(float Far, WalkTree Tree)>[] _trees = new List<(float, WalkTree)>[WalkShapes.Trees];
        private readonly List<(float X, float Y, float Angle, byte Color)> _cars = new List<(float, float, float, byte)>();
        private readonly List<MaterialPropertyBlock> _blocks = new List<MaterialPropertyBlock>();
        private readonly Vector4[] _where = new Vector4[Copies], _sizes = new Vector4[Copies], _paints = new Vector4[Copies], _clothes = new Vector4[WalkCrowd.Colors];
        private readonly Matrix4x4[] _limbs = new Matrix4x4[WalkCrowd.Joints];
        private readonly System.Numerics.Matrix4x4[] _joints = new System.Numerics.Matrix4x4[WalkCrowd.Joints];
        private int _block;
        private RenderTexture? _sun, _light, _shade, _soft;
        private readonly RenderTexture?[] _spill = new RenderTexture?[Spills], _round = new RenderTexture?[2];
        private Texture2D? _air, _glow, _glowWay, _prints;

        /// <summary>The home that is drawn now, everything in it, and its ceiling.</summary>
        private WalkInside? _inside;
        private Mesh? _home, _ceiling;
        private WalkTown? _airOf, _roundOf;

        /// <summary>Which of the two pictures of the street around is the newer one, how many of its sides are still missing, and how long ago it was finished.</summary>
        private int _newer, _missing, _shown = RoundSteps;
        private Vector2 _roundAt;
        private Vector2 _shadedAt;
        private bool _isShading;
        private WalkTown? _shadedTown;
        private WalkInside? _shadedIn;

        /// <summary>What the player sees now.</summary>
        public RenderTexture? Picture { get; private set; }

        public WalkPainter(WalkModels models, WalkPeople people, WalkBikes bikes, WalkAnimals animals)
        {
            (_bodies, _bikes, _animals) = (people, bikes, animals);
            for (int i = 0; i < _crowns.Length; i++) (_crowns[i], _trees[i]) = (MeshOf(WalkShapes.Crown(i), Copies), new List<(float, WalkTree)>());
            for (int i = 0; i < _people.Length; i++) (_people[i], _distant[i]) = (MeshOf(people.Near[i].Corners, people.Near[i].Order), MeshOf(people.Far[i].Corners, people.Far[i].Order));
            for (int i = 0; i < _near.Length; i++) (_near[i], _far[i]) = (MeshOf(WalkShapes.Car(i, true), 3), MeshOf(WalkShapes.Car(i, false), Copies));
            _spots = MakePicture(WalkShapes.Spots(256), TextureWrapMode.Repeat);
            _leaves = MakePicture(WalkShapes.Leaves(256), TextureWrapMode.Clamp);
            foreach (Material material in new[] { _city, _things, _room }) material.SetTexture(Spots, _spots);
            _things.SetTexture(Leaves, _leaves);

            var lists = new[] { new Vector4[LooksAtMost], new Vector4[LooksAtMost], new Vector4[LooksAtMost] };
            for (int i = 0; i < models.Looks.Length; i++) lists[i % WalkModels.PartsOfALook / 4][i / WalkModels.PartsOfALook][i % 4] = models.Looks[i];
            _city.SetVectorArray("_Colors", lists[0]);
            _city.SetVectorArray("_Rough", lists[1]);
            _city.SetVectorArray("_Kinds", lists[2]);
        }

        // ---- Making what is drawn ---------------------------------------------------------------------------

        private static Material Make(string shader) => new Material(Resources.Load<Shader>(shader)) { hideFlags = HideFlags.HideAndDontSave };

        /// <summary>A picture with two numbers for each dot.</summary>
        private static Texture2D MakePicture(byte[] dots, TextureWrapMode wrap)
        {
            var picture = new Texture2D(256, 256, TextureFormat.RG16, true, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = wrap, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            picture.SetPixelData(dots, 0);
            picture.Apply(true, true);
            return picture;
        }

        /// <param name="copies">Trees and cars are drawn many at a time. Each corner knows which copy it belongs to.</param>
        private static Mesh MeshOf(WalkShape shape, int copies, bool isReady = false)
        {
            int count = shape.Places.Count;
            var places = new Vector3[count * copies];
            var normals = new Vector3[count * copies];
            var colors = new Vector4[count * copies];
            var spots = new Vector2[count * copies];
            var numbers = new Vector2[count * copies];
            var order = new int[shape.Triangles.Count * copies];
            for (int copy = 0; copy < copies; copy++)
            {
                for (int i = 0; i < count; i++)
                {
                    int at = copy * count + i;
                    System.Numerics.Vector4 color = shape.Colors[i];
                    (places[at], normals[at], spots[at]) = (Of(shape.Places[i]), Of(shape.Normals[i]), new Vector2(shape.Spots[i].X, shape.Spots[i].Y));
                    colors[at] = isReady || color.W >= WalkShape.Body && color.W < WalkShape.Metal ? new Vector4(color.X, color.Y, color.Z, color.W) : new Vector4(Mathf.GammaToLinearSpace(color.X), Mathf.GammaToLinearSpace(color.Y), Mathf.GammaToLinearSpace(color.Z), color.W);
                    numbers[at] = new Vector2(copy, 0);
                }
                for (int i = 0; i < shape.Triangles.Count; i++) order[copy * shape.Triangles.Count + i] = copy * count + shape.Triangles[i];
            }
            var corners = new float[14 * places.Length];
            for (int i = 0, at = 0; i < places.Length; i++)
            {
                for (int k = 0; k < 3; k++) corners[at++] = places[i][k];
                for (int k = 0; k < 3; k++) corners[at++] = normals[i][k];
                for (int k = 0; k < 4; k++) corners[at++] = colors[i][k];
                for (int k = 0; k < 2; k++) corners[at++] = spots[i][k];
                for (int k = 0; k < 2; k++) corners[at++] = numbers[i][k];
            }
            return MeshOf(corners, order);
        }

        /// <param name="corners">Fourteen numbers for each corner: place, normal, color, and two spots.</param>
        private static Mesh MeshOf(float[] corners, int[] order)
        {
            int count = corners.Length / 14;
            var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = count > 65_535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertexBufferParams(count, new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2));
            mesh.SetVertexBufferData(corners, 0, 0, corners.Length, 0, Unchecked);
            mesh.SetTriangles(order, 0, false);
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Vector3 Of(System.Numerics.Vector3 value) => new Vector3(value.X, value.Y, value.Z);

        /// <summary>A box around the eye, for the sky.</summary>
        private static Mesh MakeDome()
        {
            var places = new Vector3[8];
            for (int i = 0; i < 8; i++) places[i] = new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1);
            var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, vertices = places };
            mesh.SetTriangles(new[] { 0, 1, 3, 0, 3, 2, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 3, 7, 1, 7, 5 }, 0);
            return mesh;
        }

        /// <summary>A flat piece of ground, one meter to each side from its middle.</summary>
        private static Mesh MakeSheet()
        {
            var mesh = new Mesh
            {
                hideFlags = HideFlags.HideAndDontSave, vertices = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) },
                normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up }, uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up },
            };
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            return mesh;
        }

        /// <summary>Makes a few models ready for the graphics chip. Making all at once would hold up the page.</summary>
        /// <returns>True once all of them are.</returns>
        public bool Prepare(WalkTown town, int most)
        {
            for (int row = town.FirstRow; row < town.Rows; row++)
            {
                for (int column = 0; column < town.Columns; column++)
                {
                    foreach (WalkThing thing in town.Things(column, row))
                    {
                        if (_meshes.ContainsKey(thing.Model)) continue;
                        if (most-- <= 0) return false;
                        MeshOf(thing.Model);
                    }
                }
            }
            return true;
        }

        private Mesh MeshOf(WalkModel model)
        {
            if (_meshes.TryGetValue(model, out Mesh known)) return known;
            int count = model.Corners.Length, faces = count / 4, all = 6 * faces, large = 6 * model.FarFaces;
            var mesh = new Mesh { name = model.Name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertexBufferParams(count, Layout);
            mesh.SetVertexBufferData(model.Corners, 0, 0, count, 0, Unchecked);
            bool isSmall = count <= 65_536;

            // The largest faces come first. They are listed once more after all the others, for models that are far away.
            mesh.SetIndexBufferParams(all + large, isSmall ? IndexFormat.UInt16 : IndexFormat.UInt32);
            if (isSmall)
            {
                var order = new ushort[all + large];
                for (int i = 0; i < order.Length; i++) order[i] = (ushort)(i % all / 6 * 4 + CornerOf(i % 6));
                mesh.SetIndexBufferData(order, 0, 0, order.Length, Unchecked);
            }
            else
            {
                var order = new int[all + large];
                for (int i = 0; i < order.Length; i++) order[i] = i % all / 6 * 4 + CornerOf(i % 6);
                mesh.SetIndexBufferData(order, 0, 0, order.Length, Unchecked);
            }
            mesh.SetSubMeshes(new[] { new SubMeshDescriptor(0, all) { vertexCount = count }, new SubMeshDescriptor(all, large) { vertexCount = count } }, Unchecked);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2);
            mesh.UploadMeshData(true);
            return _meshes[model] = mesh;
        }

        private static int CornerOf(int step) => step < 3 ? step : step == 3 ? 0 : step - 2;

        /// <summary>Forgets the models that a neighborhood does not need.</summary>
        public void Keep(ICollection<WalkModel> needed)
        {
            foreach (WalkModel model in new List<WalkModel>(_meshes.Keys))
            {
                if (needed.Contains(model)) continue;
                UnityEngine.Object.Destroy(_meshes[model]);
                _meshes.Remove(model);
            }
        }

        /// <summary>True if there is a new picture, which the page has to show from now on.</summary>
        public bool Fit(int width, int height)
        {
            if (Picture != null && Picture.width == width && Picture.height == height) return false;
            Free();
            Picture = Screen("Walk", width, height, RenderTextureFormat.ARGB32);
            _light = Screen("Light", width, height, RenderTextureFormat.ARGBHalf, 24, 4);
            _shade = Screen("Shade", (width + 1) / 2, (height + 1) / 2, RenderTextureFormat.R8);
            _soft = Screen("Soft", (width + 1) / 2, (height + 1) / 2, RenderTextureFormat.R8);
            for (int i = 0; i < Spills; i++) _spill[i] = Screen("Spill", Mathf.Max(2, width >> (i + 2)), Mathf.Max(2, height >> (i + 2)), RenderTextureFormat.ARGBHalf);
            return true;
        }

        private static RenderTexture Screen(string name, int width, int height, RenderTextureFormat format, int depth = 0, int smooth = 1)
        {
            var screen = new RenderTexture(width, height, depth, format, RenderTextureReadWrite.Linear) { name = name, hideFlags = HideFlags.HideAndDontSave, useMipMap = false, antiAliasing = smooth, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            screen.Create();
            return screen;
        }

        // ---- Drawing ----------------------------------------------------------------------------------------

        /// <summary>Draws one moment.</summary>
        /// <param name="picked">The lot with a golden edge, or null.</param>
        public void Draw(Walk walk, Tycoon.Service.LotQuote? picked)
        {
            float aspect = (float)Picture!.width / Picture.height;
            WalkCamera camera = walk.Camera(aspect);
            _commands.Clear();
            _block = 0;
            Breathe(walk.Town);
            Enter(walk.Inside);
            DrawShadows(walk);
            DrawRound(walk);
            Collect(walk, camera, aspect);

            float level = Mathf.Cos(camera.Tilt);
            var eye = new Vector3(camera.X, camera.Z, camera.Y);
            Quaternion turn = Quaternion.LookRotation(new Vector3(Mathf.Cos(camera.Angle) * level, Mathf.Sin(camera.Tilt), Mathf.Sin(camera.Angle) * level), Vector3.up);
            _commands.SetGlobalFloat(Seconds, walk.Seconds);
            _commands.SetGlobalVector(Eye, eye);
            _commands.SetGlobalFloat(Clear, walk.Sight == WalkSight.Above ? 55 : 0);
            _commands.SetRenderTarget(_light);
            _commands.ClearRenderTarget(true, true, _inside != null && walk.Sight == WalkSight.Above ? new Color(0.012f, 0.018f, 0.03f, 1000) : new Color(0, 0, 0, 1000));
            _commands.SetViewProjectionMatrices(Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(eye, turn, Vector3.one).inverse, Matrix4x4.Perspective(camera.Opening * Mathf.Rad2Deg, aspect, walk.Sight == WalkSight.Above ? 4 : _inside != null ? 0.08f : 0.12f, 700));

            bool isClose = walk.Sight == WalkSight.Behind && _inside != null && (new Vector2(walk.Player.X, walk.Player.Y) - new Vector2(camera.X, camera.Y)).sqrMagnitude < 0.8f; // With the back to a wall, the head would hide the room.
            if (walk.Sight != WalkSight.Eyes && !isClose && (walk.Riding == null || walk.Riding.IsOpen)) DrawPerson(walk.Player, true, walk.Riding);
            if (_inside != null)
            {
                _commands.DrawMesh(_home!, PlaceOf(_inside), _room, 0, 0);
                if (walk.Sight != WalkSight.Above) _commands.DrawMesh(_ceiling!, PlaceOf(_inside), _room, 0, 0);
            }
            if (_inside != null)
            {
                foreach (WalkCrowd.Person one in _inside.People) if (camera.MaySee(one.X, one.Y, one.Ground + 1, 1.2f, aspect)) DrawPerson(one, Near(one.X, one.Y, camera, FacesTo));
                foreach (WalkRide ride in _inside.Rides) if (camera.MaySee(ride.X, ride.Y, ride.Ground + 0.7f, 3, aspect)) DrawRide(ride);
            }
            if (_inside == null || walk.Sight != WalkSight.Above) DrawCity(walk, camera, aspect);
            DrawFeet(walk, camera, aspect);
            if (picked != null && _inside == null) DrawEdge(walk, picked);
            LookThroughLens(Mathf.Tan(camera.Opening / 2), aspect);
            Graphics.ExecuteCommandBuffer(_commands);
        }

        /// <summary>Everything outside. From inside of a home one sees it through the windows.</summary>
        private void DrawCity(Walk walk, in WalkCamera camera, float aspect)
        {
            foreach (WalkRide ride in walk.Rides) if ((ride != walk.Riding || walk.Sight != WalkSight.Eyes) && Near(ride.X, ride.Y, camera, CarsTo) && camera.MaySee(ride.X, ride.Y, 0.7f, 3, aspect)) DrawRide(ride);
            foreach ((WalkRide ride, float left, float near) in _forSale) DrawRide(ride, Solid, left, near);
            foreach (WalkCrowd.Person one in walk.Crowd.People) if (camera.MaySee(one.X, one.Y, 1, 1.2f, aspect) && Near(one.X, one.Y, camera, PeopleTo)) DrawPerson(one, Near(one.X, one.Y, camera, FacesTo));
            DrawCars(Solid, camera.X, camera.Y, 16);
            if (walk.Herds != null) DrawHerds(walk.Herds, camera, aspect);
            bool isOpen = walk.Sight == WalkSight.Above;
            foreach (Seen seen in _seen)
            {
                bool isFar = !seen.Thing.IsFence && seen.Far > Detailed + seen.Thing.Model.High * DetailedHigh;
                float gone = isOpen && seen.Thing.Lot != null && !seen.Thing.IsGate ? WalkTown.GoneOf(walk.Player.Y - seen.Back, seen.Thing.Model.High) : 0;
                bool isLand = seen.Thing.IsFence || seen.Thing.IsGate, clears = (isLand || (seen.Thing.IsBeach && seen.Far < WalkTown.Pitch * 2)) && walk.Sight == WalkSight.Behind && walk.Inside == null; // An umbrella or a fence never hides the player.
                MaterialPropertyBlock? cut = null;
                if (gone > 0 || clears || seen.Thing.Paints != null) (cut = Painted(seen.Thing.Paints)).SetFloat(Gone, gone);
                if (gone > 0 || clears) cut!.SetFloat(Clears, clears ? walk.Player.Ground + (isLand ? 0.02f : 1.25f) : 0);
                _commands.DrawMesh(MeshOf(seen.Thing.Model), seen.Place, _city, isFar ? 1 : 0, gone > 0 || clears ? OpenWalls : Walls, cut);
            }
            DrawTrees(Solid, Leafy);
            DrawGround(walk.Town, camera.X, camera.Y);
            if (walk.Town.Range != null) DrawGrass(camera, aspect);
        }

        /// <summary>The ground beyond the city, the sand and the sea if there is a beach, and the sky.</summary>
        private void DrawGround(WalkTown town, float x, float y)
        {
            const float far = 700;
            void Lay(float from, float to, float high, int pass) => _commands.DrawMesh(_sheet, Matrix4x4.TRS(new Vector3(x, high, (from + to) / 2), Quaternion.identity, new Vector3(far, 1, (to - from) / 2)), _things, 0, pass);
            if (town.Range != null) Lay(y - far, y + far, 0.02f, Pasture);
            else Lay(town.Shore == null ? y - far : WalkShore.Sand, y + far, -0.03f, Ground);
            if (town.Shore != null) Lay(WalkShore.Sand - 2 * far, WalkShore.Sand, 0.05f, Sea);
            _commands.DrawMesh(_dome, Matrix4x4.identity, _things, 0, Dome);
        }

        private static bool Near(float x, float y, in WalkCamera camera, float most) => (x - camera.X) * (x - camera.X) + (y - camera.Y) * (y - camera.Y) < most * most;

        /// <summary>Finds what is on the screen, the nearest first, so that what they cover is never painted.</summary>
        private void Collect(Walk walk, in WalkCamera camera, float aspect)
        {
            _seen.Clear();
            _cars.Clear();
            _forSale.Clear();
            foreach (List<(float, WalkTree)> kind in _trees) kind.Clear();
            WalkTown town = walk.Town;
            (float x, float y) = (walk.Player.X, walk.Player.Y);
            float seesTo = town.Range == null ? SeesTo : SeesToOnLand;
            int middleColumn = Mathf.FloorToInt(x / WalkTown.Pitch), middleRow = Mathf.FloorToInt(y / WalkTown.Pitch), reach = Mathf.CeilToInt(seesTo / WalkTown.Pitch);
            for (int row = middleRow - reach; row <= middleRow + reach; row++)
            {
                for (int column = middleColumn - reach; column <= middleColumn + reach; column++)
                {
                    (float left, float near) = (column * WalkTown.Pitch, row * WalkTown.Pitch);
                    foreach (WalkThing thing in town.Things(column, row))
                    {
                        WalkModel model = thing.Model;
                        (float wide, float deep) = thing.IsStreet ? (WalkTown.Pitch, WalkTown.Pitch) : (model.Wide, model.Deep);
                        float centerX = left + thing.X + wide / 2, centerY = near + thing.Y + (thing.IsStreet ? deep / 2 - WalkTown.Street : deep / 2), far = Mathf.Sqrt((centerX - x) * (centerX - x) + (centerY - y) * (centerY - y));
                        if (far > seesTo || IsHere(thing, left, near)) continue;
                        float round = thing.IsStreet ? 36 : Mathf.Sqrt(wide * wide + deep * deep + model.High * model.High) / 2 + 2;
                        if (camera.MaySee(centerX, centerY, thing.IsStreet ? 0 : model.High / 2, round, aspect)) _seen.Add(new Seen(far, near + thing.Y + deep, thing, PlaceOf(thing, left, near)));
                        if (far > TreesTo + 20) continue;
                        foreach (WalkTree tree in thing.Trees)
                        {
                            (float treeX, float treeY) = (left + tree.X, near + tree.Y);
                            float away = Mathf.Sqrt((treeX - x) * (treeX - x) + (treeY - y) * (treeY - y));
                            if (away < TreesTo && camera.MaySee(treeX, treeY, tree.Z + 3.2f * tree.High, 4 * Mathf.Max(tree.High, tree.Wide), aspect)) _trees[KindOf(tree)].Add((away, new WalkTree(treeX, treeY, tree.Z, tree.Wide, tree.High, tree.Angle)));
                        }
                        foreach (WalkRide ride in thing.Shown) if (_inside == null && Near(left + ride.X, near + ride.Y, camera, CarsTo) && camera.MaySee(left + ride.X, near + ride.Y, 0.7f, 3, aspect)) _forSale.Add((ride, left, near));
                        foreach (WalkCar car in thing.Cars) AddCar(left + car.X, near + car.Y, car.GoesNorth ? 0 : Mathf.PI / 2, Parked(car, column, row, town), camera, aspect);
                    }
                }
            }
            foreach (WalkTraffic.Car car in walk.Traffic.Cars) AddCar(car.X, car.Y, Mathf.PI / 2 - car.Angle, car.Color, camera, aspect);
            _seen.Sort((a, b) => a.Far.CompareTo(b.Far));
        }

        private void AddCar(float x, float y, float angle, byte color, in WalkCamera camera, float aspect)
        {
            if (Near(x, y, camera, CarsTo) && camera.MaySee(x, y, 0.7f, 2.6f, aspect)) _cars.Add((x, y, angle, color));
        }

        /// <summary>Which car is parked here. The plan of a street is the same for many blocks, but the cars should not be.</summary>
        private static byte Parked(in WalkCar car, int column, int row, WalkTown town)
        {
            int block = (column % town.Columns + town.Columns) % town.Columns * 31 + (row % town.Rows + town.Rows) % town.Rows * 17;
            return Palette.Level((block + Mathf.RoundToInt(car.X * 3) * 5 + Mathf.RoundToInt(car.Y * 3) * 11 & 0x7fff) * 7919 % 1000 % (WalkTraffic.Paints * WalkShapes.Cars));
        }

        private static int KindOf(in WalkTree tree) => (int)(Mathf.Abs(tree.X * 7.3f + tree.Y * 3.1f) % WalkShapes.Trees);

        /// <summary>Those in the north of a block are turned around.</summary>
        private static Matrix4x4 PlaceOf(WalkThing thing, float left, float near)
        {
            var place = new Vector3(left + thing.X + (thing.Back ? thing.Model.Wide : 0), thing.IsStreet ? 0 : 0.05f, near + thing.Y + (thing.Back ? thing.Model.Deep : 0));
            Matrix4x4 at = Matrix4x4.Translate(place);
            if (thing.Back) at.m00 = at.m22 = -1;
            return at;
        }

        /// <summary>The colors of a home that somebody painted. A block may have been used for another building before, so it always gets all of them.</summary>
        private MaterialPropertyBlock Painted(System.Numerics.Vector4[]? paints)
        {
            MaterialPropertyBlock block = Block();
            for (int part = 0; part < 3; part++) _coats[part + 1] = paints == null ? default : new Vector4(paints[part].X, paints[part].Y, paints[part].Z, paints[part].W);
            block.SetVectorArray(Coats, _coats);
            block.SetFloat(Gone, 0);
            return block;
        }

        private MaterialPropertyBlock Block()
        {
            if (_block == _blocks.Count) _blocks.Add(new MaterialPropertyBlock());
            return _blocks[_block++];
        }

        /// <summary>What the player owns has a shape of its own, so it is not drawn with the other cars.</summary>
        private void DrawRide(WalkRide ride, int pass = Solid, float left = 0, float near = 0)
        {
            if (!_rides.TryGetValue(ride.Kind, out Mesh mesh)) _rides[ride.Kind] = mesh = MeshOf(ride.Kind == WalkRideKind.Motorcycle ? WalkShapes.Ride() : _bikes[ride.Kind], 1);
            Array.Clear(_sizes, 0, Copies);
            (_where[0], _sizes[0]) = (new Vector4(left + ride.X, ride.Ground + ride.Hovers, near + ride.Y, Mathf.PI / 2 - ride.Angle), new Vector4(1, 1, ride.Lean, 0));
            _paints[0] = Linear((ride.Paint >> 16 & 255) / 255f, (ride.Paint >> 8 & 255) / 255f, (ride.Paint & 255) / 255f);
            Vector4 light = default;
            if (_inside != null && _inside.Rides.Contains(ride))
            {
                System.Numerics.Vector3 here = _inside.LightAt(ride.X, ride.Y, 1.6f);
                light = new Vector4(here.X, here.Y, here.Z, _inside.Z + _inside.Home.High);
            }
            DrawCopies(mesh, pass, light);
        }

        private void DrawPerson(WalkCrowd.Person one, bool isNear, WalkRide? ride = null)
        {
            WalkCrowd.Pose(one, _bodies.Joints[one.Kind], _joints, ride);
            for (int i = 0; i < _joints.Length; i++)
            {
                // Those have rows where Unity has columns.
                System.Numerics.Matrix4x4 m = _joints[i];
                _limbs[i] = new Matrix4x4(new Vector4(m.M11, m.M12, m.M13, m.M14), new Vector4(m.M21, m.M22, m.M23, m.M24), new Vector4(m.M31, m.M32, m.M33, m.M34), new Vector4(m.M41, m.M42, m.M43, m.M44));
            }
            for (int i = 0; i < _clothes.Length; i++) _clothes[i] = Linear(one.Colors[i].X, one.Colors[i].Y, one.Colors[i].Z);
            MaterialPropertyBlock block = Block();
            block.SetMatrixArray(Joints, _limbs);
            block.SetVectorArray(Clothes, _clothes);
            if (_inside != null && ride == null && one.Ground == _inside.Z)
            {
                System.Numerics.Vector3 light = _inside.LightAt(one.X, one.Y, 1.2f);
                block.SetVector(Flat, new Vector4(light.X, light.Y, light.Z, 1));
            }
            _commands.DrawMesh((isNear ? _people : _distant)[one.Kind], Matrix4x4.identity, _things, 0, Cloth, block);
        }

        private static Vector4 Linear(float red, float green, float blue) => new Vector4(Mathf.GammaToLinearSpace(red), Mathf.GammaToLinearSpace(green), Mathf.GammaToLinearSpace(blue), 1);

        /// <summary>The animals, many at a time. Those nearby have every detail.</summary>
        private void DrawHerds(WalkHerds herds, in WalkCamera camera, float aspect)
        {
            for (int kind = 0; kind < _furry.Length; kind++)
            {
                int look = kind / 2, count = 0;
                bool isNear = kind % 2 == 0;
                int most = isNear ? FurryCopies : Copies;
                foreach (WalkHerds.Animal one in herds.Animals)
                {
                    if (one.Look != look || Near(one.X, one.Y, camera, FurTo) != isNear || !Near(one.X, one.Y, camera, AnimalsTo) || !camera.MaySee(one.X, one.Y, 0.8f, 1.8f, aspect)) continue;
                    (_where[count], _sizes[count], _poses[count]) = (new Vector4(one.X, one.Ground, one.Y, Mathf.PI / 2 - one.Angle), new Vector4(one.Size, one.Size, 0, 0), new Vector4(one.Grazes, one.Walks, one.Stride % (2 * Mathf.PI), 0));
                    if (++count == most) DrawHerd(kind, ref count);
                }
                if (count > 0) DrawHerd(kind, ref count);
            }
        }

        private void DrawHerd(int kind, ref int count)
        {
            int look = kind / 2;
            WalkPeople.Body body = (kind % 2 == 0 ? _animals.Near : _animals.Far)[look];
            Mesh mesh = _furry[kind] ??= MeshOf(Many(body, kind % 2 == 0 ? FurryCopies : Copies), Many(body.Order, body.Count, kind % 2 == 0 ? FurryCopies : Copies));
            Array.Clear(_sizes, count, Copies - count);
            count = 0;
            float[] legs = _animals.Legs[look];
            for (int i = 0; i < 2; i++) _legs[i] = new Vector4(legs[4 * i], legs[4 * i + 1], legs[4 * i + 2], legs[4 * i + 3]);
            MaterialPropertyBlock block = Block();
            block.SetVectorArray(Where, _where);
            block.SetVectorArray(Sizes, _sizes);
            block.SetVectorArray(Poses, _poses);
            block.SetVectorArray(Legs, _legs);
            _commands.DrawMesh(mesh, Matrix4x4.identity, _things, 0, Furry, block);
        }

        /// <summary>The same body several times. Each corner knows which one it belongs to.</summary>
        private static float[] Many(WalkPeople.Body body, int copies)
        {
            var all = new float[copies * body.Corners.Length];
            for (int copy = 0; copy < copies; copy++)
            {
                Array.Copy(body.Corners, 0, all, copy * body.Corners.Length, body.Corners.Length);
                for (int i = 0; i < body.Count; i++) all[copy * body.Corners.Length + i * WalkPeople.Numbers + 12] = copy;
            }
            return all;
        }

        private static int[] Many(int[] order, int count, int copies)
        {
            var all = new int[copies * order.Length];
            for (int i = 0; i < all.Length; i++) all[i] = order[i % order.Length] + i / order.Length * count;
            return all;
        }

        /// <summary>Blades of grass around the eye. Farther away the color of the ground is enough.</summary>
        private void DrawGrass(in WalkCamera camera, float aspect)
        {
            if (camera.Z > GrassTo) return;
            _grass ??= MeshOf(WalkShapes.Grass(), Copies, true);
            const float side = WalkShapes.GrassSide;
            int middleX = Mathf.FloorToInt(camera.X / side), middleY = Mathf.FloorToInt(camera.Y / side), reach = Mathf.CeilToInt(GrassTo / side), count = 0;
            for (int y = middleY - reach; y <= middleY + reach; y++)
            {
                for (int x = middleX - reach; x <= middleX + reach; x++)
                {
                    (float atX, float atY) = ((x + 0.5f) * side, (y + 0.5f) * side);
                    if (!Near(atX, atY, camera, GrassTo + side * 0.5f) || !camera.MaySee(atX, atY, 0.1f, side * 0.75f, aspect)) continue;
                    (_where[count], _sizes[count]) = (new Vector4(atX, 0.02f, atY, ((x * 7 + y * 13) & 3) * Mathf.PI / 2), new Vector4(1, 1, 0, 0));
                    if (++count < Copies) continue;
                    DrawCopies(_grass, Grassy);
                    count = 0;
                }
            }
            if (count == 0) return;
            Array.Clear(_sizes, count, Copies - count);
            DrawCopies(_grass, Grassy);
        }

        /// <summary>Those that are near have all of their details.</summary>
        private void DrawCars(int pass, float x, float y, float near)
        {
            for (int kind = 0; kind < 2 * WalkShapes.Cars; kind++)
            {
                bool isNear = kind >= WalkShapes.Cars;
                int most = isNear ? 3 : Copies, count = 0;
                Mesh mesh = (isNear ? _near : _far)[kind % WalkShapes.Cars];
                foreach ((float carX, float carY, float angle, byte color) in _cars)
                {
                    if (color / WalkTraffic.Paints % WalkShapes.Cars != kind % WalkShapes.Cars || (carX - x) * (carX - x) + (carY - y) * (carY - y) < near * near != isNear) continue;
                    uint paint = CarPaints[color % WalkTraffic.Paints];
                    (_where[count], _sizes[count], _paints[count]) = (new Vector4(carX, 0.02f, carY, angle), new Vector4(1, 1, 0, 0), Linear((paint >> 16 & 255) / 255f, (paint >> 8 & 255) / 255f, (paint & 255) / 255f));
                    if (++count < most) continue;
                    DrawCopies(mesh, pass);
                    count = 0;
                }
                if (count == 0) continue;
                Array.Clear(_sizes, count, Copies - count);
                DrawCopies(mesh, pass);
            }
        }

        private void DrawTrees(int trunks, int leaves)
        {
            for (int kind = 0; kind < _crowns.Length; kind++)
            {
                List<(float Far, WalkTree Tree)> trees = _trees[kind];
                trees.Sort((a, b) => a.Far.CompareTo(b.Far));
                for (int from = 0; from < trees.Count; from += Copies)
                {
                    for (int i = 0; i < Copies; i++)
                    {
                        _sizes[i] = default;
                        if (from + i >= trees.Count) continue;
                        WalkTree tree = trees[from + i].Tree;
                        (_where[i], _sizes[i]) = (new Vector4(tree.X, tree.Z, tree.Y, tree.Angle), new Vector4(tree.Wide, tree.High, 0, tree.Angle > 9 ? 1 : 0)); // Some have red leaves, see export.py.
                    }
                    DrawCopies(_trunk, trunks);
                    DrawCopies(_crowns[kind], leaves);
                }
            }
        }

        private void DrawCopies(Mesh mesh, int pass, Vector4 light = default)
        {
            MaterialPropertyBlock block = Block();
            block.SetVectorArray(Where, _where);
            block.SetVectorArray(Sizes, _sizes);
            block.SetVectorArray(Paints, _paints);
            if (light.w > 0) block.SetVector(Flat, light);
            _commands.DrawMesh(mesh, Matrix4x4.identity, _things, 0, pass, block);
        }

        /// <summary>A soft shadow under everybody who moves, so that they stand on the ground.</summary>
        private void DrawFeet(Walk walk, in WalkCamera camera, float aspect)
        {
            MaterialPropertyBlock feet = Block();
            feet.SetVector(Flat, new Vector4(0, 0, 0, 0.5f));
            MaterialPropertyBlock wheels = Block();
            wheels.SetVector(Flat, new Vector4(0, 0, 0, 0.85f));
            MaterialPropertyBlock cars = Block();
            cars.SetVector(Flat, new Vector4(1, 0, 0, 0.95f)); // The first number: with corners, and dark up to its edge, or a car would seem to float.
            void Under(float x, float y, float high, float wide, float length, float angle, bool isDark = false, bool isCar = false) =>
                _commands.DrawMesh(_sheet, Matrix4x4.TRS(new Vector3(x, high, y), Quaternion.Euler(0, angle * Mathf.Rad2Deg, 0), new Vector3(wide, 1, length)), _things, 0, Soft, isCar ? cars : isDark ? wheels : feet);
            foreach (WalkRide ride in walk.Rides) if (_inside == null && Near(ride.X, ride.Y, camera, 60)) Under(ride.X, ride.Y, 0.03f, ride.WideHalf * (ride.IsBike ? 1.45f : 1.25f), ride.LongHalf * 1.13f, Mathf.PI / 2 - ride.Angle, true, !ride.IsBike);
            if (walk.Sight != WalkSight.Eyes && walk.Riding == null) Under(walk.Player.X, walk.Player.Y, walk.Player.Ground + 0.022f, 0.42f, 0.42f, 0);
            if (_inside != null)
            {
                foreach (WalkCrowd.Person one in _inside.People) Under(one.X, one.Y, one.Ground + 0.022f, 0.42f, 0.42f, 0);
                foreach (WalkRide ride in _inside.Rides) Under(ride.X, ride.Y, ride.Ground + 0.012f, ride.WideHalf * (ride.IsBike ? 1.4f : 1.25f), ride.LongHalf * 1.13f, Mathf.PI / 2 - ride.Angle, true, !ride.IsBike);
                return;
            }
            foreach (WalkCrowd.Person one in walk.Crowd.People) if (camera.MaySee(one.X, one.Y, 0.2f, 0.5f, aspect) && Near(one.X, one.Y, camera, 40)) Under(one.X, one.Y, one.Ground + 0.01f, 0.42f, 0.42f, 0);
            if (walk.Herds != null)
            {
                foreach (WalkHerds.Animal one in walk.Herds.Animals)
                {
                    if (!Near(one.X, one.Y, camera, 70) || !camera.MaySee(one.X, one.Y, 0.2f, 1.6f, aspect)) continue;
                    (float wide, float length) = one.Look > 3 && one.Look < 6 ? (0.5f, 0.85f) : one.Look == 6 ? (0.95f, 1.75f) : (0.75f, 1.45f); // Sheep and goats, a bison, or a cow or a horse.
                    Under(one.X, one.Y, one.Ground + 0.025f, wide * one.Size, length * one.Size, Mathf.PI / 2 - one.Angle, true);
                }
            }
            foreach ((WalkRide ride, float left, float near) in _forSale) Under(left + ride.X, near + ride.Y, ride.Ground + 0.012f, ride.WideHalf * (ride.IsBike ? 1.4f : 1.25f), ride.LongHalf * 1.13f, Mathf.PI / 2 - ride.Angle, true, !ride.IsBike);
            foreach ((float x, float y, float angle, _) in _cars) if (Near(x, y, camera, 60)) Under(x, y, 0.03f, 1.2f, 2.7f, angle, true, true);
        }

        private void DrawEdge(Walk walk, Tycoon.Service.LotQuote picked)
        {
            (float left, float near) = walk.PlaceOf(picked);
            float wide = picked.Size == 1 ? WalkTown.Lot : WalkTown.Block, deep = picked.Size == 4 ? WalkTown.Block : WalkTown.Lot;
            if (picked.IsRange)
            {
                // Along the top of the fence.
                (wide, deep) = (picked.FieldsWide * WalkRange.Field - WalkTown.Street + 2 * WalkRange.Out, picked.FieldsDeep * WalkRange.Field - WalkTown.Street + 2 * WalkRange.Out);
                (left, near) = (left - WalkRange.Out, near + WalkTown.Block + WalkRange.Out - deep);
            }
            const float thick = 0.09f;
            float high = picked.IsRange ? 1.42f : 0.36f;
            MaterialPropertyBlock gold = Block();
            gold.SetVector(Flat, new Vector4(2.2f, 1.05f, 0.2f, 1)); // It glows, and becomes the gold of the pages.
            void Side(float x, float y, float halfWide, float halfDeep) => _commands.DrawMesh(_sheet, Matrix4x4.TRS(new Vector3(x, high, y), Quaternion.identity, new Vector3(halfWide, 1, halfDeep)), _things, 0, Plain, gold);
            Side(left + wide / 2, near + thick, wide / 2, thick);
            Side(left + wide / 2, near + deep - thick, wide / 2, thick);
            Side(left + thick, near + deep / 2, thick, deep / 2);
            Side(left + wide - thick, near + deep / 2, thick, deep / 2);
        }

        // ---- What the sun sees ------------------------------------------------------------------------------

        private void DrawShadows(Walk walk)
        {
            var at = new Vector2(walk.Player.X, walk.Player.Y);
            float redrawn = walk.Riding == null ? Redrawn : RedrawnRiding;
            _isShading = _sun == null || !_sun.IsCreated() || _shadedTown != walk.Town || _shadedIn != walk.Inside || (at - _shadedAt).sqrMagnitude >= redrawn * redrawn;
            if (!_isShading) return;
            if (_sun == null) _sun = new RenderTexture(SunDots, SunDots, 16, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { name = "Sun", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            if (!_sun.IsCreated()) _sun.Create();
            (_shadedAt, _shadedTown, _shadedIn) = (at, walk.Town, walk.Inside);
            float shaded = walk.Inside == null ? Shaded : ShadedInside;

            // The sun looks from far away along its rays. The same direction as in WalkLight.cginc.
            var toSun = new Vector3(0.426835f, 0.613117f, -0.664756f);
            Vector3 across = Vector3.Cross(Vector3.up, toSun).normalized, up = Vector3.Cross(toSun, across), middle = new Vector3(at.x, walk.Inside?.Z ?? 0, at.y);
            Vector4 Row(Vector3 way, float reach) => new Vector4(way.x / reach, way.y / reach, way.z / reach, 0.5f - Vector3.Dot(way, middle) / reach);
            _commands.SetGlobalVector(SunAcross, Row(across, 2 * shaded));
            _commands.SetGlobalVector(SunUp, Row(up, 2 * shaded));
            _commands.SetGlobalVector(SunDeep, Row(-toSun, 420));
            _commands.SetGlobalFloat(SunSide, SunDots);
            _commands.SetGlobalTexture(SunDepths, _sun);
            _commands.SetRenderTarget(_sun);
            _commands.ClearRenderTarget(true, true, Color.white);

            // High buildings outside of the lit part still throw their shadow into it.
            int column = Mathf.FloorToInt(at.x / WalkTown.Pitch), row = Mathf.FloorToInt(at.y / WalkTown.Pitch);
            foreach (List<(float, WalkTree)> kind in _trees) kind.Clear();
            _cars.Clear();
            int longer = walk.Town.Range == null ? 0 : 3; // The sides of a fence begin up to so many blocks away.
            for (int r = row - 5 - longer; r <= row + 2; r++)
            {
                for (int c = column - 2 - longer; c <= column + 5; c++)
                {
                    (float left, float near) = (c * WalkTown.Pitch, r * WalkTown.Pitch);
                    foreach (WalkThing thing in walk.Town.Things(c, r))
                    {
                        Vector3 center = new Vector3(left + thing.X + thing.Model.Wide / 2, 0, near + thing.Y + thing.Model.Deep / 2) - middle;
                        float half = shaded + Mathf.Max(21, Mathf.Max(thing.Model.Wide, thing.Model.Deep) / 2), rise = thing.IsStreet ? 0 : thing.Model.High, low = Vector3.Dot(center, up);
                        if (Mathf.Abs(Vector3.Dot(center, across)) > half || low > half || low + rise * up.y < -half) continue;
                        if (!thing.IsStreet && !IsHere(thing, left, near)) _commands.DrawMesh(MeshOf(thing.Model), PlaceOf(thing, left, near), _city, 0, DeepWalls);
                        foreach (WalkTree tree in thing.Trees) _trees[KindOf(tree)].Add((0, new WalkTree(left + tree.X, near + tree.Y, tree.Z, tree.Wide, tree.High, tree.Angle)));
                        foreach (WalkCar car in thing.Cars) _cars.Add((left + car.X, near + car.Y, car.GoesNorth ? 0 : Mathf.PI / 2, Parked(car, c, r, walk.Town)));
                    }
                }
            }
            if (_inside != null) foreach (Mesh mesh in new[] { _home!, _ceiling! }) _commands.DrawMesh(mesh, PlaceOf(_inside), _room, 0, 1);
            if (_inside != null) foreach (WalkRide ride in _inside.Rides) DrawRide(ride, DeepSolid);
            DrawTrees(DeepSolid, DeepLeafy);
            DrawCars(DeepSolid, at.x, at.y, 0);
        }

        // ---- What shines and glows --------------------------------------------------------------------------

        /// <summary>Hands the light between the buildings to the graphics chip.</summary>
        private void Breathe(WalkTown town)
        {
            if (_airOf == town && _air != null) return;
            _airOf = town;
            if (_air != null) UnityEngine.Object.Destroy(_air);
            WalkAir air = town.Air;
            _air = new Texture2D(air.Wide, air.Deep, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            _air.SetPixelData(air.Dots, 0);
            _air.Apply(false, true);
            _city.SetTexture(Air, _air);
            _things.SetTexture(Air, _air);
            var size = new Vector4(1 / (town.Columns * WalkTown.Pitch), 1 / ((town.Rows + air.South) * WalkTown.Pitch), town.Shore == null ? 0 : town.Rows * WalkTown.Pitch, 0.5f - air.South * WalkTown.Pitch);
            if (_worn != null) UnityEngine.Object.Destroy(_worn);
            _worn = null;
            if (town.Range != null)
            {
                _worn = new Texture2D(WalkRange.Dots, WalkRange.Dots, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                _worn.SetPixelData(town.Range.Ground, 0);
                _worn.Apply(true, true);
                _things.SetTexture(Worn, _worn);
                System.Numerics.Vector4[] soil = town.Range.Soil;
                for (int i = 0; i < _soil.Length; i++) _soil[i] = new Vector4(soil[i].X, soil[i].Y, soil[i].Z, soil[i].W);
                _things.SetVectorArray(Soil, _soil);
            }
            _city.SetVector(AirSize, size);
            _things.SetVector(AirSize, size);
        }

        /// <summary>Takes the home the player came into, or lets the last one go.</summary>
        private void Enter(WalkInside? inside)
        {
            if (_inside == inside) return;
            _inside = inside;
            foreach (UnityEngine.Object? one in new UnityEngine.Object?[] { _home, _ceiling, _glow, _glowWay }) if (one != null) UnityEngine.Object.Destroy(one);
            (_home, _ceiling, _glow, _glowWay) = (null, null, null, null);
            if (inside == null) return;
            (_home, _ceiling) = (MeshOf(inside.Home.Shape, 1, true), MeshOf(inside.Home.Ceiling, 1, true));
            if (inside.Home.Tables.Count > 0 && _prints == null)
            {
                // Everything printed in a casino. Only those who go into one need it.
                var packed = Resources.Load<TextAsset>("Art/city-prints");
                _prints = new Texture2D(2, 2, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
                _prints.LoadImage(packed.bytes, true);
                _prints.wrapMode = TextureWrapMode.Clamp;
                Resources.UnloadAsset(packed);
                _room.SetTexture(Prints, _prints);
            }
            WalkGlow glow = inside.Glow;
            Texture2D Picture(byte[] dots)
            {
                var picture = new Texture2D(glow.Wide * glow.Layers, glow.Deep, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                picture.SetPixelData(dots, 0);
                picture.Apply(false, true);
                return picture;
            }
            (_glow, _glowWay) = (Picture(glow.Light), Picture(glow.Way));
            _room.SetTexture(Glow, _glow);
            _room.SetTexture(GlowWay, _glowWay);
            _room.SetFloat(Sunny, inside.Home.Tables.Count > 0 ? 0 : 1);
            _room.SetVector(GlowSize, new Vector4(glow.Wide, glow.Deep, glow.Layers, glow.PerMeter));
            static Vector4[] Ours(System.Numerics.Vector4[] all) => Array.ConvertAll(all, one => new Vector4(one.X, one.Y, one.Z, one.W));
            _room.SetVectorArray(MirrorLow, Ours(inside.Home.MirrorLow));
            _room.SetVectorArray(MirrorHigh, Ours(inside.Home.MirrorHigh));
            _room.SetVectorArray(MirrorColor, Ours(inside.Home.MirrorColor));
        }

        private static Matrix4x4 PlaceOf(WalkInside inside)
        {
            Matrix4x4 at = Matrix4x4.Translate(new Vector3(inside.X, inside.Z, inside.Y));
            if (inside.Back) at.m00 = at.m22 = -1;
            return at;
        }

        /// <summary>True for the building the player is in. Its rooms take the place of the model.</summary>
        private bool IsHere(WalkThing thing, float left, float near)
        {
            if (_inside == null || thing.Lot == null || thing.Lot.Number != _inside.Lot.Number) return false;
            return Mathf.Abs(left + thing.X + thing.Wide / 2 - _inside.X) < WalkTown.Block && Mathf.Abs(near + thing.Y + thing.Deep / 2 - _inside.Y) < WalkTown.Block;
        }

        /// <summary>Paints the street around the player for windows and cars to mirror, one of its four sides in a frame.</summary>
        private void DrawRound(Walk walk)
        {
            var at = new Vector2(walk.Player.X, walk.Player.Y);
            bool isNew = _roundOf != walk.Town || _round[0] == null || !_round[0]!.IsCreated();
            for (int i = 0; i < 2; i++) if (_round[i] == null || !_round[i]!.IsCreated()) _round[i] = Screen("Round", 4 * RoundDots, RoundDots, RenderTextureFormat.ARGBHalf, 24);
            float redrawn = walk.Riding == null ? RoundRedrawn : RoundRedrawnRiding;
            if (isNew || (!_isShading && _missing == 0 && _shown >= RoundSteps && (at - _roundAt).sqrMagnitude > redrawn * redrawn)) // Not in the same frame as the shadows.
            {
                _newer = 1 - _newer;
                (_roundAt, _roundOf, _missing, _shown) = (at, walk.Town, 4, 0);
            }
            RenderTexture now = _round[_newer]!, before = _round[1 - _newer]!;
            _commands.SetGlobalTexture(RoundBefore, before);
            _commands.SetGlobalTexture(RoundNow, before); // Never the one that is being painted.
            _commands.SetGlobalFloat(RoundMix, 0);
            if (isNew)
            {
                _commands.SetRenderTarget(before);
                _commands.ClearRenderTarget(true, true, new Color(0.16f, 0.16f, 0.18f, 1));
            }
            for (int most = isNew ? 4 : _isShading ? 0 : 1; most > 0 && _missing > 0; most--)
            {
                int side = 4 - _missing--;
                _commands.SetRenderTarget(now);
                _commands.SetViewport(new Rect(0, 0, 4 * RoundDots, RoundDots));
                if (side == 0) _commands.ClearRenderTarget(true, true, Color.black);
                _commands.SetViewport(new Rect(side * RoundDots, 0, RoundDots, RoundDots));
                float angle = Mathf.PI / 2 - side * Mathf.PI / 2;
                var eye = new Vector3(_roundAt.x, 2.6f, _roundAt.y);
                var ahead = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                _commands.SetGlobalVector(Eye, eye);
                _commands.SetGlobalFloat(Clear, 0);
                _commands.SetViewProjectionMatrices(Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(eye, Quaternion.LookRotation(ahead, Vector3.up), Vector3.one).inverse, Matrix4x4.Perspective(90, 1, 0.5f, 700));
                int column = Mathf.FloorToInt(_roundAt.x / WalkTown.Pitch), row = Mathf.FloorToInt(_roundAt.y / WalkTown.Pitch), reach = Mathf.CeilToInt(RoundSees / WalkTown.Pitch);
                for (int r = row - reach; r <= row + reach; r++)
                {
                    for (int c = column - reach; c <= column + reach; c++)
                    {
                        (float left, float near) = (c * WalkTown.Pitch, r * WalkTown.Pitch);
                        foreach (WalkThing thing in walk.Town.Things(c, r))
                        {
                            if (IsHere(thing, left, near)) continue;
                            (float wide, float deep) = thing.IsStreet ? (WalkTown.Pitch, WalkTown.Pitch) : (thing.Model.Wide, thing.Model.Deep);
                            Vector3 off = new Vector3(left + thing.X + wide / 2, 0, near + thing.Y + (thing.IsStreet ? deep / 2 - WalkTown.Street : deep / 2)) - eye;
                            float round = (wide + deep) * 0.36f, forward = off.x * ahead.x + off.z * ahead.z, aside = Mathf.Abs(off.x * ahead.z - off.z * ahead.x);
                            if (forward < -round || aside > forward + round * 1.5f || forward > RoundSees) continue;
                            _commands.DrawMesh(MeshOf(thing.Model), PlaceOf(thing, left, near), _city, 1, Walls, thing.Paints == null ? null : Painted(thing.Paints));
                        }
                    }
                }
                DrawGround(walk.Town, eye.x, eye.z);
            }
            if (_missing > 0) return;
            _shown = isNew ? RoundSteps : _shown + 1;
            _commands.SetGlobalTexture(RoundNow, now);
            _commands.SetGlobalFloat(RoundMix, Mathf.Clamp01((float)_shown / RoundSteps));
        }

        /// <summary>From the light of the walk to the picture on the page.</summary>
        private void LookThroughLens(float high, float aspect)
        {
            _commands.SetGlobalTexture(Light, _light!);
            _commands.SetGlobalVector(Lens, new Vector4(high * aspect, high, _light!.height, _inside == null ? 1 : 0.45f));
            Through(_light, _shade!, Shade);
            Through(_shade!, _soft!, Softer);
            Through(_light, _spill[0]!, Bright);
            for (int i = 1; i < Spills; i++) Through(_spill[i - 1]!, _spill[i]!, Smaller);
            for (int i = Spills - 1; i > 0; i--) Through(_spill[i]!, _spill[i - 1]!, Larger);
            _commands.SetGlobalTexture(ShadeAt, _soft!);
            _commands.SetGlobalTexture(Spill, _spill[0]!);
            Through(_light, Picture!, Together);
        }

        private void Through(RenderTexture from, RenderTexture to, int pass)
        {
            _commands.SetGlobalTexture(From, from);
            _commands.SetGlobalVector(Dot, new Vector4(1f / from.width, 1f / from.height, 0, 0));
            _commands.SetRenderTarget(to);
            _commands.DrawMesh(_sheet, Matrix4x4.identity, _lens, 0, pass);
        }

        private static void Drop(ref RenderTexture? screen)
        {
            if (screen == null) return;
            screen.Release();
            UnityEngine.Object.Destroy(screen);
            screen = null;
        }

        private void Free()
        {
            RenderTexture? picture = Picture;
            Drop(ref picture);
            Picture = null;
            Drop(ref _light);
            Drop(ref _shade);
            Drop(ref _soft);
            for (int i = 0; i < Spills; i++) Drop(ref _spill[i]);
        }

        public void Dispose()
        {
            Enter(null);
            Free();
            Drop(ref _sun);
            for (int i = 0; i < _round.Length; i++) Drop(ref _round[i]);
            foreach (UnityEngine.Object? one in new UnityEngine.Object?[] { _air, _worn, _grass }) if (one != null) UnityEngine.Object.Destroy(one);
            foreach (Mesh? mesh in _furry) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (_prints != null) UnityEngine.Object.Destroy(_prints);
            Keep(Array.Empty<WalkModel>());
            foreach (Mesh mesh in _rides.Values) UnityEngine.Object.Destroy(mesh);
            foreach (Mesh[] meshes in new[] { _crowns, _people, _distant, _near, _far }) foreach (Mesh mesh in meshes) UnityEngine.Object.Destroy(mesh);
            foreach (UnityEngine.Object one in new UnityEngine.Object[] { _trunk, _dome, _sheet, _spots, _leaves, _city, _things, _lens, _room }) UnityEngine.Object.Destroy(one);
            _commands.Release();
        }
    }
}
