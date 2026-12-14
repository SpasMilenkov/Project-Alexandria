import type { AccountAccessSummary } from "@/api/adminAudit";

import { LoginFailureReason } from "@/enums/login-failure-reason";
import { describeUserAgent } from "@/utils/user-agent";

export const ACCESS_WINDOW_OPTIONS = [
  { label: "30d", value: 30 },
  { label: "60d", value: 60 },
  { label: "90d", value: 90 },
] as const;

export type AccessWindowDays = (typeof ACCESS_WINDOW_OPTIONS)[number]["value"];

export const DEFAULT_ACCESS_WINDOW: AccessWindowDays = 30;

export const WIDEST_ACCESS_WINDOW: AccessWindowDays = 90;

export const FAILURE_REASON_LABELS: Record<LoginFailureReason, string> = {
  [LoginFailureReason.UnknownUser]: "No account with that email",
  [LoginFailureReason.BadPassword]: "Wrong password",
  [LoginFailureReason.LockedOut]: "Account was locked",
  [LoginFailureReason.NotAllowed]: "Sign-in not allowed",
};

export const failureReasonLabel = (reason: LoginFailureReason): string =>
  FAILURE_REASON_LABELS[reason] ?? "Other";

// Two sessions in the same browser read as one device, so labels are deduplicated.
export const sessionDeviceLabels = (userAgents: string[]): string[] => [
  ...new Set(userAgents.map((agent) => describeUserAgent(agent).label)),
];

export const isLockedOut = (account: AccountAccessSummary, now = Date.now()): boolean => {
  if (!account.lockoutEnd) return false;

  return new Date(account.lockoutEnd).getTime() > now;
};

export const isWithinDays = (iso: string, days: number, now = Date.now()): boolean =>
  new Date(iso).getTime() >= now - days * 24 * 60 * 60 * 1000;

// Reads as a sentence under the failed sign-in count.
export const failedTrendCaption = (current: number, previous: number, days: number): string => {
  const period = `the ${days} days before`;
  const difference = current - previous;

  if (difference === 0) return `Same as ${period}`;
  if (difference > 0) return `${difference} more than ${period}`;

  return `${-difference} fewer than ${period}`;
};

export const LOOPBACK_LABEL = "This server";

export const LOCAL_NETWORK_LABEL = "Your local network";

// 10/8, 172.16/12, 192.168/16 and link-local 169.254/16.
const PRIVATE_IPV4 = [/^10\./u, /^172\.(?:1[6-9]|2\d|3[01])\./u, /^192\.168\./u, /^169\.254\./u];

// Unique local fc00::/7 and link-local fe80::/10. Only a full first group can carry
// those prefixes, so a shortened one like "fd1:" (really 0fd1) falls outside them.
const PRIVATE_IPV6 = [/^f[cd][0-9a-f]{2}:/u, /^fe[89ab][0-9a-f]:/u];

// A friendly name for addresses that never leave the server or the LAN, guessed from the
// range alone. Public addresses get none and are shown as they are.
export const networkLabel = (ipAddress: string): string | null => {
  // The API may record IPv4 clients in their IPv6-mapped form.
  const address = ipAddress
    .trim()
    .toLowerCase()
    .replace(/^::ffff:/u, "");

  if (address === "::1" || address.startsWith("127.")) return LOOPBACK_LABEL;
  if (PRIVATE_IPV4.some((range) => range.test(address))) return LOCAL_NETWORK_LABEL;
  if (PRIVATE_IPV6.some((range) => range.test(address))) return LOCAL_NETWORK_LABEL;

  return null;
};
