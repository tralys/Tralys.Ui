namespace Tralys.Ui;

/// <summary>The kinds of input a node's own handlers take, as <see cref="Node.Inputs"/> reads them.</summary>
[Flags]
public enum NodeInputs : ushort
{
    None = 0,

    /// <summary><c>onClick</c>.</summary>
    Click = 1,

    /// <summary><c>onDoubleClick</c>.</summary>
    DoubleClick = 2,

    /// <summary><c>onLongPress</c>.</summary>
    LongPress = 4,

    /// <summary><c>onContextMenu</c>.</summary>
    ContextMenu = 8,

    /// <summary><c>onPreviewPointerDown</c>, <c>onPointerDown</c>, <c>onPointerUp</c> or <c>onPointerCancel</c>.</summary>
    Pointer = 16,

    /// <summary><c>onPointerMove</c>.</summary>
    PointerDrag = 32,

    /// <summary><c>onHoverChange</c>.</summary>
    Hover = 64,

    /// <summary><c>onWheel</c>.</summary>
    Wheel = 128,

    /// <summary><c>onKeyDown</c> or <c>onKeyUp</c>.</summary>
    Keys = 256,

    /// <summary><c>dragData</c> or <c>onDrag</c>.</summary>
    DragSource = 512,

    /// <summary><c>onDrop</c> or <c>onDragOver</c>.</summary>
    DropTarget = 1024,

    /// <summary><c>onGamepad</c>.</summary>
    Gamepad = 2048,
}
