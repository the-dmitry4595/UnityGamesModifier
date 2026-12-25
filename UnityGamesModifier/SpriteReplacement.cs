using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityGamesModifier;

// Sprite.texture is read-only. Rebuild the sprite and retain its slice and pivot.
internal static class SpriteReplacement
{
    internal static void Bind(Replacements<Texture>.Rule rule, Object owner, Sprite original,
        Func<Sprite> read, Action<Sprite> write)
    {
        Texture2D source = original.texture;
        Sprite generated = null;

        void Release()
        {
            if (generated) Object.Destroy(generated);
            generated = null;
        }

        void Set(Texture next)
        {
            if (next == source)
            {
                write(original);
                return;
            }

            var texture = (Texture2D)next;
            float sx = (float)texture.width / source.width;
            float sy = (float)texture.height / source.height;
            Rect r = original.rect;
            var rect = new Rect(r.x * sx, r.y * sy, r.width * sx, r.height * sy);
            var pivot = new Vector2(original.pivot.x / r.width, original.pivot.y / r.height);
            Vector4 b = original.border;
            var border = new Vector4(b.x * sx, b.y * sy, b.z * sx, b.w * sy);
            var sprite = Sprite.Create(texture, rect, pivot, original.pixelsPerUnit * sx,
                0, SpriteMeshType.FullRect, border);
            if (!sprite) throw new InvalidOperationException("Failed to create a replacement sprite.");
            sprite.name = original.name;
            Release();
            generated = sprite;
            write(sprite);
        }

        rule.Bind(owner, source, () => generated && read() == generated ? generated.texture : null, Set, Release);
    }
}
