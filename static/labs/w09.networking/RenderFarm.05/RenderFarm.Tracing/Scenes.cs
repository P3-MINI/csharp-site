namespace RenderFarm.Tracing;

public static class Scenes
{
    public static Scene Default()
    {
        Scene world = new Scene();

        // Sky sphere - the only light source
        world.Add(new Sphere(new Vector3(0, 0, 0), 1000.0f, new EmissiveMaterial(new Vector3(0.5f, 0.7f, 1.0f))));

        // Ground
        world.Add(new Plane(new Vector3(0, -0.5f, 0), new Vector3(0, 1, 0), new Lambertian(new Vector3(0.5f, 0.5f, 0.5f))));

        // Three large spheres: matte in the middle, mirror on the left, brushed gold on the right
        world.Add(new Sphere(new Vector3(0, 0, -1.2f), 0.5f, new Lambertian(new Vector3(0.8f, 0.2f, 0.2f))));
        world.Add(new Sphere(new Vector3(-1.05f, 0, -1.2f), 0.5f, new Metal(new Vector3(0.9f, 0.9f, 0.9f))));
        world.Add(new Sphere(new Vector3(1.05f, 0, -1.2f), 0.5f, new Metal(new Vector3(0.8f, 0.6f, 0.2f), 0.3f)));

        // Small spheres in front
        world.Add(new Sphere(new Vector3(-0.45f, -0.35f, -0.45f), 0.15f, new Lambertian(new Vector3(0.2f, 0.4f, 0.9f))));
        world.Add(new Sphere(new Vector3(0.45f, -0.35f, -0.45f), 0.15f, new Metal(new Vector3(0.3f, 0.8f, 0.4f), 0.1f)));

        return world;
    }

    public static Camera DefaultCamera() => new Camera
    {
        ImageWidth = 640,
        Position = new Vector3(0, 0.3f, 1),
        Target = new Vector3(0, 0, -1.2f),
        Fov = 70.0f,
        SamplesPerPixel = 100,
        MaxDepth = 10,
    };
}
