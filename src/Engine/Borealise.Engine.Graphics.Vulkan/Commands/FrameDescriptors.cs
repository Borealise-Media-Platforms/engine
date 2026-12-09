// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-02.

using Borealise.Engine.Graphics.Vulkan.Device;
using Borealise.Engine.Graphics.Vulkan.Instance;
using Silk.NET.Vulkan;

namespace Borealise.Engine.Graphics.Vulkan.Commands;

/// <summary>
/// Descriptor sets for one frame in flight, on GPUs without push descriptors (Vulkan 1.3: most Android devices). Draws
/// allocate a set whenever their bindings change; the pools are reset as a whole when the frame slot comes round again,
/// and a full pool is followed by another, so a busy frame never runs out.
/// </summary>
internal sealed unsafe class FrameDescriptors(VulkanContext context) : IDisposable
{
    private const uint SetsPerPool = 1024;
    private readonly List<DescriptorPool> _pools = [];
    private int _current;

    /// <summary>Frees every set of the frame. The caller has waited for the slot's fence.</summary>
    public void Reset()
    {
        foreach (var pool in _pools)
        {
            VulkanInstance.Check(context.Vk.ResetDescriptorPool(context.Device, pool, 0), "vkResetDescriptorPool");
        }

        _current = 0;
    }

    public DescriptorSet Allocate(DescriptorSetLayout layout)
    {
        while (true)
        {
            if (_current == _pools.Count)
            {
                _pools.Add(CreatePool());
            }

            var info = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = _pools[_current], DescriptorSetCount = 1, PSetLayouts = &layout };
            DescriptorSet set;
            var result = context.Vk.AllocateDescriptorSets(context.Device, &info, &set);
            if (result == Result.Success)
            {
                return set;
            }

            if (result is not (Result.ErrorOutOfPoolMemory or Result.ErrorFragmentedPool))
            {
                VulkanInstance.Check(result, "vkAllocateDescriptorSets");
            }

            _current++; // this pool is full: the next one (made when needed)
        }
    }

    public void Dispose()
    {
        foreach (var pool in _pools)
        {
            context.Vk.DestroyDescriptorPool(context.Device, pool, null); // frees its sets
        }
    }

    private DescriptorPool CreatePool()
    {
        var sizes = stackalloc DescriptorPoolSize[2];
        sizes[0] = new DescriptorPoolSize(DescriptorType.CombinedImageSampler, SetsPerPool * 4);
        sizes[1] = new DescriptorPoolSize(DescriptorType.UniformBuffer, SetsPerPool * 2);
        var info = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = SetsPerPool, PoolSizeCount = 2, PPoolSizes = sizes };
        DescriptorPool pool;
        VulkanInstance.Check(context.Vk.CreateDescriptorPool(context.Device, &info, null, &pool), "vkCreateDescriptorPool");
        return pool;
    }
}
