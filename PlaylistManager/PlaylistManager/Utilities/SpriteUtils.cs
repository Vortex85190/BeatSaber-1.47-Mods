using System.IO;
using System.Reflection;
using UnityEngine;

namespace PlaylistManager.Utilities
{
    internal static class SpriteUtils
    {
        public static Sprite LoadSpriteRaw(byte[] image, float pixelsPerUnit = 100f)
        {
            if (image == null || image.Length == 0)
                return null;
            var tex = new Texture2D(2, 2);
            if (!ImageConversion.LoadImage(tex, image))
            {
                Object.Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
        }

        public static Sprite FindSpriteInAssembly(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream(path);
            if (stream == null)
                return null;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return LoadSpriteRaw(ms.ToArray());
        }
    }
}
