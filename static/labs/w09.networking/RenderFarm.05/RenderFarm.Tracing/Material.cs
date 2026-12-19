using System.Text.Json.Serialization;

namespace RenderFarm.Tracing;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(Lambertian), "lambertian")]
[JsonDerivedType(typeof(Metal), "metal")]
[JsonDerivedType(typeof(EmissiveMaterial), "emissive")]
public abstract class Material
{
    public abstract bool Scatter(in Ray rIn, ref HitInfo hitInfo, out Vector3 attenuation, out Ray scattered);

    public virtual Vector3 Emit()
    {
        return new Vector3(0, 0, 0);
    }
}
