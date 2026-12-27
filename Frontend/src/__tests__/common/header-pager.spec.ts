import { shallowMount } from "@vue/test-utils";
import { describe, expect, it } from "vitest";

import HeaderPager from "@/components/common/HeaderPager.vue";

const mountPager = (page: number, total: number) =>
  shallowMount(HeaderPager, { props: { label: "Pages", page, pageSize: 50, total } });

describe("header pager", () => {
  it("steps back to the last page when the open one is gone", async () => {
    const wrapper = mountPager(3, 101);

    await wrapper.setProps({ total: 100 });
    expect(wrapper.emitted("update:page")).toEqual([[2]]);
    wrapper.unmount();
  });

  it("stays on the page while its total is unknown", async () => {
    const wrapper = mountPager(2, 60);

    await wrapper.setProps({ total: 0 });
    await wrapper.setProps({ total: 60 });
    expect(wrapper.emitted("update:page")).toBeUndefined();
    wrapper.unmount();
  });
});
