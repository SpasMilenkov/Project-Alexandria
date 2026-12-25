import { PiniaColada } from "@pinia/colada";
import { flushPromises, shallowMount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import { monitoringApi } from "@/api/monitoring";
import { statusApi } from "@/api/status";
import ServiceStatus from "@/views/dashboard/admin/ServiceStatus.vue";

vi.mock("vue-router", async (original) => ({
  ...(await original<object>()),
  useRouter: () => ({ push: vi.fn() }),
}));

const mountPage = async () => {
  const health = vi.spyOn(statusApi, "getServerStatus").mockResolvedValue({
    checkedAt: "2026-12-24T10:00:00Z",
    checks: [],
    duration: 5,
    status: "Healthy",
    summary: { degraded: 0, healthy: 0, unhealthy: 0 },
  } as never);
  const resources = vi.spyOn(statusApi, "getServerResources").mockResolvedValue({} as never);
  const wrapper = shallowMount(ServiceStatus, {
    global: {
      plugins: [createPinia(), PiniaColada],
      stubs: {
        Button: { props: ["loading"], template: '<button :data-loading="loading" />' },
        Tooltip: { template: "<div><slot /></div>" },
      },
    },
  });
  await flushPromises();
  health.mockClear();
  resources.mockClear();

  return { button: wrapper.get("button"), health, resources, wrapper };
};

describe("System vitals refresh", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.spyOn(monitoringApi, "getStatusHistory").mockResolvedValue([] as never);
    vi.spyOn(monitoringApi, "getAllUptimes").mockResolvedValue([]);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it("polls health and process stats without spinning the refresh button", async () => {
    const { button, health, resources, wrapper } = await mountPage();

    await vi.advanceTimersByTimeAsync(15_000);
    expect(resources).toHaveBeenCalledTimes(1);
    expect(health).not.toHaveBeenCalled();

    health.mockReturnValue(new Promise(() => {}));
    await vi.advanceTimersByTimeAsync(15_000);
    expect(resources).toHaveBeenCalledTimes(2);
    expect(health).toHaveBeenCalledTimes(1);
    expect(button.attributes("data-loading")).toBe("false");
    wrapper.unmount();
  });

  it("asks the server again on a click right after loading", async () => {
    const { button, health, resources, wrapper } = await mountPage();

    await button.trigger("click");

    expect(health).toHaveBeenCalledTimes(1);
    expect(resources).toHaveBeenCalledTimes(1);
    expect(button.attributes("data-loading")).toBe("true");
    await flushPromises();
    expect(button.attributes("data-loading")).toBe("false");
    wrapper.unmount();
  });
});
