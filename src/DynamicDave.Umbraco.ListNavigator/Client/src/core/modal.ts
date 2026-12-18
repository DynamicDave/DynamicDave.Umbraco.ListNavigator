/**
 * True when `el` sits inside a modal: walks up through parents and shadow-root hosts and stops at the
 * first element whose tag starts with `uui-modal-` or `umb-modal` (e.g. `uui-modal-sidebar`, `umb-modal-element`).
 */
export function isInsideModal(el: Element | null): boolean {
  let node: Node | null = el;
  while (node) {
    if (node.nodeType === 1) {
      const tag = (node as Element).localName;
      if (tag.startsWith("uui-modal-") || tag.startsWith("umb-modal")) return true;
    }
    const parent: Node | null = node.parentNode;
    // A shadow root has no parent node; continue at its host.
    node = parent && parent.nodeType === 11 && "host" in parent ? (parent as ShadowRoot).host : parent;
  }
  return false;
}
