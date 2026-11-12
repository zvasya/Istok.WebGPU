struct PerFrameData {
    viewProjection: mat4x4<f32>,
};

@group(0) @binding(0) var<uniform> perFrame: PerFrameData;
@group(0) @binding(1) var<storage, read> worldPositions: array<mat4x4<f32>>;
@group(0) @binding(2) var<storage, read> colors: array<vec4<f32>>;

const indices = array<u32, 36>(
    0, 2, 1, 2, 3, 1, 5, 4, 1, 1, 4, 0,
    0, 4, 6, 0, 6, 2, 6, 5, 7, 6, 4, 5,
    2, 6, 3, 6, 7, 3, 7, 1, 3, 7, 5, 1
);
const normals = array<vec3<f32>, 6>(
    vec3<f32>(0, -1, 0), vec3<f32>(0, 0, -1), vec3<f32>(-1, 0, 0),
    vec3<f32>(0, 1, 0), vec3<f32>(0, 0, 1), vec3<f32>(1, 0, 0)
);

struct VertexOutput {
    @builtin(position) position: vec4<f32>,
    @location(0) color: vec3<f32>,
    @location(1) height: f32,
};

@vertex
fn vs_main(@builtin(vertex_index) vertex: u32, @builtin(instance_index) instance: u32) -> VertexOutput {
    let index = indices[vertex];
    let local = vec3<f32>(f32(index & 1u), f32((index & 4u) >> 2u), f32((index & 2u) >> 1u))
        - vec3<f32>(0.5);
    // All motion and rotation are computed by the ECS system on the CPU.
    let world = worldPositions[instance];
    let position = world * vec4<f32>(local, 1.0);
    let normal = normalize((world * vec4<f32>(normals[vertex / 6u], 0.0)).xyz);
    let light = 0.28 + 0.72 * max(dot(normal, normalize(vec3<f32>(0.4, 0.8, 0.6))), 0.0);

    var output: VertexOutput;
    output.position = perFrame.viewProjection * position;
    output.color = colors[instance].rgb * light;
    output.height = position.y;
    return output;
}

@fragment
fn fs_main(input: VertexOutput) -> @location(0) vec4<f32> {
    let fade = smoothstep(0.0, 7.0, input.height);
    return vec4<f32>(input.color * (0.4 + 0.6 * fade), 1.0);
}
