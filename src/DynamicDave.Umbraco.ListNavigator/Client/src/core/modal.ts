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

function isModalTag(el: Element): boolean {
  const tag = el.localName;
  return tag.startsWith("uui-modal-") || tag.startsWith("umb-modal");
}

/**
 * True when a modal is open over the page: the event came from inside one (`path` is `composedPath()`), or the
 * backoffice modal container (or a bare `uui-modal-container`) holds an open modal.
 */
export function isModalEvent(path: readonly EventTarget[], doc: Document): boolean {
  if (path.some((node) => node instanceof Element && isModalTag(node))) return true;
  const containers: Element[] = [...doc.querySelectorAll("uui-modal-container")];
  for (const backoffice of doc.querySelectorAll("umb-backoffice-modal-container")) {
    containers.push(...(backoffice.shadowRoot?.querySelectorAll("uui-modal-container") ?? []), backoffice);
  }
  return containers.some((container) => [...container.children].some(isModalTag));
}
