using System.Text.Json.Serialization;

namespace RenderFarm.Tracing;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(Sphere), "sphere")]
[JsonDerivedType(typeof(Plane), "plane")]
public interface IHittable
{
    bool Hit(Ray ray, float tMin, float tMax, out HitInfo hitInfo);
}
