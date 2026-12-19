namespace RenderFarm.Tracing;

public class Metal : Material
{
    public Vector3 Albedo { get; set; }
    public float Fuzz { get; set; }

    public Metal(Vector3 albedo, float fuzz = 0.0f)
    {
        Albedo = albedo;
        Fuzz = Math.Clamp(fuzz, 0.0f, 1.0f);
    }

    public override bool Scatter(in Ray rIn, ref HitInfo hitInfo, out Vector3 attenuation, out Ray scattered)
    {
        // Mirror reflection, perturbed by a random vector for a brushed-metal look
        Vector3 reflected = Vector3.Reflect(rIn.Direction.Normalize(), hitInfo.Normal);
        reflected += Fuzz * Vector3.RandomUnitVector();

        scattered = new Ray(hitInfo.Position, reflected);
        attenuation = Albedo;

        // Rays scattered below the surface are absorbed
        return Vector3.Dot(scattered.Direction, hitInfo.Normal) > 0;
    }
}
