// @vitest-environment happy-dom
import { afterEach, describe, expect, it } from "vitest";
import { isInsideModal } from "../src/core/modal";

afterEach(() => {
  document.body.innerHTML = "";
});

describe("isInsideModal", () => {
  it("isInsideModal_finds_host_through_shadow_roots", () => {
    const modal = document.createElement("uui-modal-sidebar");
    document.body.append(modal);
    const modalShadow = modal.attachShadow({ mode: "open" });
    const div = document.createElement("div");
    modalShadow.append(div);
    const divShadow = div.attachShadow({ mode: "open" });
    const target = document.createElement("umb-collection-pagination");
    divShadow.append(target);

    expect(isInsideModal(target)).toBe(true);
  });

  it("isInsideModal_is_false_for_a_plain_workspace_element", () => {
    const workspace = document.createElement("umb-workspace-editor");
    document.body.append(workspace);
    const shadow = workspace.attachShadow({ mode: "open" });
    const target = document.createElement("umb-collection-pagination");
    shadow.append(target);

    expect(isInsideModal(target)).toBe(false);
  });

  it("isInsideModal_finds_umb_modal_element_in_light_dom", () => {
    const modal = document.createElement("umb-modal-element");
    const inner = document.createElement("section");
    const target = document.createElement("umb-collection-pagination");
    inner.append(target);
    modal.append(inner);
    document.body.append(modal);

    expect(isInsideModal(target)).toBe(true);
  });

  it("isInsideModal_is_false_for_null_and_detached_elements", () => {
    expect(isInsideModal(null)).toBe(false);
    expect(isInsideModal(document.createElement("umb-collection-pagination"))).toBe(false);
  });
});
