import { describe, expect, it } from "vitest";

import {
  activeBackbones,
  backbonePoints,
  backboneQueue,
} from "@/features/monitoring/analysis-dashboard";

describe("activeBackbones", () => {
  it("lists only models with work on record, Effnet first", () => {
    expect(activeBackbones([{ backbone: "Maest" }], [{ backbone: "Effnet" }])).toEqual([
      "Effnet",
      "Maest",
    ]);
    expect(activeBackbones([{ backbone: "Maest" }], [])).toEqual(["Maest"]);
  });
});

describe("backboneQueue", () => {
  it("counts one model's waiting and running files", () => {
    expect(
      backboneQueue(
        [
          { backbone: "Effnet", count: 4, status: "Queued" },
          { backbone: "Effnet", count: 1, status: "Processing" },
          { backbone: "Effnet", count: 9, status: "Ready" },
          { backbone: "Maest", count: 7, status: "Queued" },
        ],
        "Effnet",
      ),
    ).toEqual({ running: 1, waiting: 4 });
  });
});

describe("backbonePoints", () => {
  it("keeps one model's buckets in the shared shape", () => {
    expect(
      backbonePoints(
        [
          {
            backbone: "Effnet",
            bucket: "2026-12-12T09:00:00Z",
            failed: 1,
            failureRate: 0.25,
            succeeded: 3,
            total: 4,
          },
          {
            backbone: "Maest",
            bucket: "2026-12-12T09:00:00Z",
            failed: 0,
            failureRate: 0,
            succeeded: 2,
            total: 2,
          },
        ],
        "Effnet",
      ),
    ).toEqual([{ bucketStart: "2026-12-12T09:00:00Z", failed: 1, total: 4 }]);
  });
});
