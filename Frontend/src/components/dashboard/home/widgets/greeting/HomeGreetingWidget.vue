<script setup lang="ts">
import { computed } from "vue";

import type { HomeWidget } from "@/types/home";

import HomeGreetingDecoration from "@/components/dashboard/home/widgets/greeting/HomeGreetingDecoration.vue";
import HomeGreetingLandscape from "@/components/dashboard/home/widgets/greeting/HomeGreetingLandscape.vue";
import { useMinuteNow } from "@/composables/useMinuteNow";
import {
  HomeGreetingDecoration as Decoration,
  HomeGreetingStyle,
  HomeHorizontalAlignment,
} from "@/enums/home-widget";
import { homeClockDateLabels } from "@/features/home/widgets/clock/clock";
import { homeGreetingParts } from "@/features/home/widgets/greeting";
import { useAuthStore } from "@/stores/auth";

const STYLE_CLASSES: Record<HomeGreetingStyle, string> = {
  [HomeGreetingStyle.Minimal]: "greeting-minimal",
  [HomeGreetingStyle.Welcome]: "greeting-welcome",
  [HomeGreetingStyle.Landscape]: "greeting-landscape",
};

const ALIGNMENT_CLASSES: Record<HomeHorizontalAlignment, string> = {
  [HomeHorizontalAlignment.Left]: "greeting-left",
  [HomeHorizontalAlignment.Center]: "greeting-center",
  [HomeHorizontalAlignment.Right]: "greeting-right",
};

const { widget } = defineProps<{ widget: HomeWidget }>();
const auth = useAuthStore();
const now = useMinuteNow();
const timestamp = computed(() => now.value.getTime());

const heading = computed(() =>
  homeGreetingParts(timestamp.value, widget.options, auth.user?.user.name),
);

const date = computed(() => homeClockDateLabels(timestamp.value, undefined));

const subtitle = computed(() => widget.options.greetingSubtitle.trim());

const landscape = computed(() => widget.options.greetingStyle === HomeGreetingStyle.Landscape);

const decorated = computed(
  () => !landscape.value && widget.options.greetingDecoration !== Decoration.None,
);

const quietText = computed(() =>
  landscape.value ? "text-gray-200 dark:text-gray-200" : "text-gray-600 dark:text-gray-400",
);
</script>

<template>
  <div class="greeting-body relative flex min-h-0 min-w-0 flex-1 flex-col">
    <component
      :is="landscape ? HomeGreetingLandscape : 'div'"
      v-bind="landscape ? { scene: widget.options.greetingScene, timestamp } : {}"
      :class="{ 'greeting-scroll absolute inset-0 overflow-auto': !landscape }"
    >
      <div
        class="greeting-content"
        :class="[
          STYLE_CLASSES[widget.options.greetingStyle],
          ALIGNMENT_CLASSES[widget.options.greetingAlignment],
        ]"
        :data-greeting-style="widget.options.greetingStyle"
      >
        <div v-if="decorated" class="greeting-art shrink-0 text-gray-600 dark:text-gray-400">
          <HomeGreetingDecoration
            :decoration="widget.options.greetingDecoration"
            :color-mode="widget.options.greetingColorMode"
          />
        </div>

        <div class="greeting-copy min-w-0">
          <p
            v-if="widget.options.greetingShowDate"
            class="greeting-date text-xs font-medium"
            :class="quietText"
          >
            <span class="greeting-date-full">{{ date.date }}</span>
            <span class="greeting-date-compact">{{ date.compactDate }}</span>
          </p>

          <h2
            class="greeting-heading"
            :class="landscape ? 'text-white dark:text-white' : 'text-gray-900 dark:text-gray-100'"
          >
            <template v-if="heading.name"
              ><span class="greeting-lead">{{ heading.lead }},{{ " " }}</span>
              <span class="greeting-name">{{ heading.name }}{{ heading.ending }}</span></template
            >
            <span v-else class="greeting-name">{{ heading.lead }}{{ heading.ending }}</span>
          </h2>

          <p v-if="subtitle" class="greeting-subtitle text-sm" :class="quietText">
            {{ subtitle }}
          </p>
        </div>
      </div>
    </component>
  </div>
</template>

<style scoped>
.greeting-body {
  container: greeting-body / size;
}

.greeting-content {
  --art: 48px;
  display: flex;
  align-items: center;
  gap: 1rem;
  min-height: 100%;
}

.greeting-copy {
  overflow-wrap: anywhere;
}

/* The artwork is drawn on a 16 pixel grid, so it only ever grows in whole steps of it. */
.greeting-art {
  width: var(--art);
  height: var(--art);
}

.greeting-heading {
  font-size: clamp(1.125rem, min(5.4cqi, 20cqb), 2.75rem);
  letter-spacing: -0.02em;
  line-height: 1.1;
}

.greeting-lead {
  font-weight: 400;
}

.greeting-name {
  font-weight: 700;
}

.greeting-date {
  margin-bottom: 0.375rem;
}

.greeting-date-compact {
  display: none;
}

.greeting-subtitle {
  margin-top: 0.5rem;
  line-height: 1.5;
}

.greeting-center {
  justify-content: center;
  text-align: center;
}

.greeting-right {
  justify-content: flex-end;
  text-align: right;
}

.greeting-welcome {
  --art: 64px;
  flex-direction: column;
  align-items: flex-start;
  justify-content: center;
}

.greeting-welcome.greeting-center {
  align-items: center;
}

.greeting-welcome.greeting-right {
  align-items: flex-end;
}

/* The name gets a line of its own, set as large as the card allows. */
.greeting-welcome .greeting-lead {
  display: block;
  font-size: max(0.5em, 0.8125rem);
  line-height: 1.3;
  letter-spacing: -0.01em;
}

.greeting-welcome .greeting-heading {
  font-size: clamp(1.5rem, min(12cqi, 26cqb), 6rem);
  line-height: 1;
}

.greeting-welcome .greeting-name {
  font-weight: 800;
  letter-spacing: -0.035em;
}

.greeting-landscape {
  min-height: 0;
}

.greeting-landscape .greeting-heading {
  font-size: clamp(1.125rem, min(6cqi, 13cqb), 3.25rem);
}

.greeting-landscape .greeting-subtitle {
  margin-top: 0.25rem;
}

@container greeting-body (min-width: 420px) and (min-height: 220px) {
  .greeting-minimal {
    --art: 64px;
    gap: 1.5rem;
  }

  .greeting-welcome {
    --art: 96px;
  }
}

@container greeting-body (min-width: 640px) and (min-height: 340px) {
  .greeting-minimal {
    --art: 96px;
  }

  .greeting-welcome {
    --art: 128px;
  }
}

@container greeting-body (max-width: 240px) {
  .greeting-minimal {
    flex-direction: column;
    align-items: flex-start;
    justify-content: center;
  }

  .greeting-minimal.greeting-center {
    align-items: center;
  }

  .greeting-minimal.greeting-right {
    align-items: flex-end;
  }
}

/* With room to spare on the side, the artwork stands across from the name. */
@container greeting-body (min-aspect-ratio: 5 / 3) {
  .greeting-welcome {
    flex-direction: row-reverse;
    align-items: center;
    justify-content: space-between;
  }

  .greeting-welcome.greeting-center {
    justify-content: center;
  }

  .greeting-welcome.greeting-right {
    flex-direction: row;
    align-items: center;
  }
}

@container greeting-body (max-height: 160px) {
  .greeting-content {
    --art: 48px;
    flex-direction: row;
    align-items: center;
    justify-content: flex-start;
    gap: 0.75rem;
  }

  .greeting-content.greeting-center {
    align-items: center;
    justify-content: center;
  }

  .greeting-content.greeting-right {
    align-items: center;
    justify-content: flex-end;
  }

  .greeting-heading {
    font-size: clamp(1rem, min(6cqi, 24cqb), 2rem);
  }

  .greeting-welcome .greeting-heading {
    font-size: clamp(1.125rem, min(9cqi, 30cqb), 2.75rem);
  }

  .greeting-landscape .greeting-heading {
    font-size: clamp(1rem, min(6cqi, 17cqb), 1.5rem);
  }

  .greeting-subtitle {
    margin-top: 0.25rem;
    font-size: 0.75rem;
    line-height: 1rem;
  }

  .greeting-date {
    margin-bottom: 0.125rem;
  }

  .greeting-date-full {
    display: none;
  }

  .greeting-date-compact {
    display: inline;
  }

  /* The picture needs the room more than the second line does. */
  .greeting-landscape .greeting-subtitle {
    display: none;
  }
}

/* A low, wide picture puts the date across from the name, on the same line. */
@container greeting-body (min-width: 420px) and (max-height: 160px) {
  .greeting-landscape .greeting-copy {
    display: flex;
    flex: 1;
    flex-direction: row-reverse;
    align-items: baseline;
    justify-content: space-between;
    gap: 1rem;
  }

  .greeting-landscape.greeting-right .greeting-copy {
    flex-direction: row;
  }

  .greeting-landscape .greeting-date {
    flex-shrink: 0;
    margin: 0;
  }
}

@container greeting-body (max-width: 240px) and (max-height: 160px) {
  .greeting-art {
    display: none;
  }
}

@container greeting-body (max-width: 240px) and (max-height: 112px) {
  .greeting-date {
    display: none;
  }
}
</style>
