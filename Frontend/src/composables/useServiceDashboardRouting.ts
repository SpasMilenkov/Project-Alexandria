import { useRouter } from "vue-router";

import type { ServiceType } from "@/enums";

import {
  type DeepLinkParams,
  FALLBACK_ROUTE,
  SERVICE_DASHBOARD_ROUTES,
} from "@/features/monitoring/service-routing";

export const useServiceDashboardRouting = () => {
  const router = useRouter();

  // A service without a dashboard, or whose dashboard route is not registered, opens the
  // incident timeline instead, so the link is never dead.
  const goToServiceDetail = (service: ServiceType, params: DeepLinkParams = {}): void => {
    const targetPath = SERVICE_DASHBOARD_ROUTES[service] ?? FALLBACK_ROUTE;
    const resolved = router.resolve(targetPath);

    const isFallback = resolved.matched.length === 0 || targetPath === FALLBACK_ROUTE;

    // Dashboards show an open incident as a banner and read nothing from the address.
    if (!isFallback) {
      void router.push({ path: targetPath });
      return;
    }

    // The timeline filters to the service and lands on the incident's moment.
    const query: Record<string, string> = {
      service: String(service),
      serviceType: String(service),
    };
    if (params.from) query.from = params.from;
    if (params.to) query.to = params.to;
    if (params.severity !== undefined) query.severity = String(params.severity);
    if (params.eventId) query.eventId = params.eventId;

    void router.push({ path: FALLBACK_ROUTE, query });
  };

  return { goToServiceDetail };
};
