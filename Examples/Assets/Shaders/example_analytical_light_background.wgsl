// Present the linear opaque capture, with output encoding only at the final surface.
@group(0) @binding(0) var background: texture_2d<f32>;
@group(0) @binding(1) var backgroundSampler: sampler;
struct Display { count: u32, exposure: f32, padding: vec2<u32> };
@group(0) @binding(2) var<uniform> display: Display;
// Exposure followed by Reinhard compression; the HDR render path uses exposure = 0.
fn displayColor(color: vec3<f32>, exposure: f32) -> vec3<f32> {
    if (exposure <= 0.0) { return color; }
    let exposed = max(color, vec3<f32>(0.0)) * exposure;
    return exposed / (vec3<f32>(1.0) + exposed);
}
fn presentColor(color: vec4<f32>) -> vec4<f32> {
    // The white page background is independent of photographic exposure.
    let rgb = mix(vec3<f32>(1.0), displayColor(color.rgb, display.exposure), color.a);
    return vec4<f32>(rgb, 1.0);
}
struct Output { @builtin(position) position: vec4<f32>, @location(0) uv: vec2<f32> };
@vertex
fn vs_main(@builtin(vertex_index) index: u32) -> Output {
    let positions = array<vec2<f32>, 3>(vec2<f32>(-1.0, -1.0), vec2<f32>(3.0, -1.0), vec2<f32>(-1.0, 3.0));
    let p = positions[index];
    return Output(vec4<f32>(p, 0.0, 1.0), p * vec2<f32>(0.5, -0.5) + 0.5);
}
@fragment
fn fs_linear(input: Output) -> @location(0) vec4<f32> {
    return presentColor(textureSampleLevel(background, backgroundSampler, input.uv, 0.0));
}
@fragment
fn fs_gamma(input: Output) -> @location(0) vec4<f32> {
    let color = presentColor(textureSampleLevel(background, backgroundSampler, input.uv, 0.0));
    return vec4<f32>(pow(max(color.rgb, vec3<f32>(0.0)), vec3<f32>(1.0 / 2.2)), color.a);
}
