# AQUASTAR's body for the Blender render scripts (fighter3_arena_frames.py, fighter3_menu_frames.py).
# Her Mixamo-rigged FBX (SourceArt/Fighter3/AquaStar.fbx) needs two things done after it is imported:
#   - her size: the file says "centimetres" but her coordinates are metres, so Blender brings her in at 1/100 size;
#   - her material: the file has the mesh and the skeleton but no materials, so her own textures
#     (SourceArt/Fighter3/Textures, taken from her original model) are applied.
import bpy, os

TEXTURES = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "SourceArt", "Fighter3", "Textures")


def image_node(tree, name, colour):
    node = tree.nodes.new('ShaderNodeTexImage')
    node.image = bpy.data.images.load(os.path.join(TEXTURES, name))
    node.image.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'
    node.image.alpha_mode = 'NONE'                # the maps carry no transparency: ignore their alpha channel
    return node


def prepare(objs):
    """Stands her up at full size (1.8 m) and gives every mesh in objs her material: base colour, metallic, roughness
    and normal map."""
    for o in objs:
        if o.type == 'ARMATURE':
            o.scale = (1.0, 1.0, 1.0)
    bpy.context.view_layer.update()
    mat = bpy.data.materials.new("AquaStar")
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes['Principled BSDF']
    normal = tree.nodes.new('ShaderNodeNormalMap')
    tree.links.new(image_node(tree, "AquaStar_basecolor.jpg", True).outputs['Color'], bsdf.inputs['Base Color'])
    tree.links.new(image_node(tree, "AquaStar_metallic.png", False).outputs['Color'], bsdf.inputs['Metallic'])
    tree.links.new(image_node(tree, "AquaStar_roughness.png", False).outputs['Color'], bsdf.inputs['Roughness'])
    tree.links.new(image_node(tree, "AquaStar_normal.jpg", False).outputs['Color'], normal.inputs['Color'])
    tree.links.new(normal.outputs['Normal'], bsdf.inputs['Normal'])
    for o in objs:
        if o.type == 'MESH':
            o.data.materials.clear()
            o.data.materials.append(mat)
