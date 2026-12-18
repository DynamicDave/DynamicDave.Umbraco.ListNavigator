// @vitest-environment happy-dom
import { afterEach, describe, expect, it } from "vitest";
import { isInsideModal, isModalEvent } from "../src/core/modal";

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

describe("isModalEvent", () => {
  it("isModalEvent_true_when_path_contains_a_modal_element", () => {
    const modal = document.createElement("uui-modal-sidebar");
    const input = document.createElement("input");
    modal.append(input);
    document.body.append(modal);
    expect(isModalEvent([input, modal, document.body, document], document)).toBe(true);
  });

  it("isModalEvent_true_when_the_backoffice_modal_container_has_an_open_modal", () => {
    const backoffice = document.createElement("umb-backoffice-modal-container");
    const shadow = backoffice.attachShadow({ mode: "open" });
    const container = document.createElement("uui-modal-container");
    container.append(document.createElement("uui-modal-sidebar"));
    shadow.append(container);
    document.body.append(backoffice);
    expect(isModalEvent([document.body], document)).toBe(true);
  });

  it("isModalEvent_false_without_a_modal", () => {
    const backoffice = document.createElement("umb-backoffice-modal-container");
    const shadow = backoffice.attachShadow({ mode: "open" });
    shadow.append(document.createElement("uui-modal-container"));
    document.body.append(backoffice);
    const input = document.createElement("input");
    document.body.append(input);
    expect(isModalEvent([input, document.body, document], document)).toBe(false);
  });
});
