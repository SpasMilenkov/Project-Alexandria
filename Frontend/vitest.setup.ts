import { vi } from "vitest";

vi.mock("@/utils/logger", () => ({
  logger: { debug: vi.fn(), log: vi.fn(), error: vi.fn(), warn: vi.fn() },
}));

HTMLAnchorElement.prototype.click = vi.fn();
