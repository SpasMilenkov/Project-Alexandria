import { clamp } from "@/utils/math";

const DAY = 86_400_000;
const SYNODIC_MONTH = 29.530588853;
const KNOWN_NEW_MOON = Date.UTC(2000, 0, 6, 18, 14);
const TILT = (23.44 * Math.PI) / 180;
const MIDDLE_LATITUDE = 45;
const NO_DST_LATITUDE = 25;

export const TWILIGHT_HOURS = 1.5;

export interface LandscapeSky {
  /** Hours since local midnight, with minutes as a fraction. */
  hour: number;
  sunrise: number;
  sunset: number;
  /** How far along the day the sun is: 0 rising, 1 setting, beyond that it is below the ground. */
  sun: number | null;
  /** The same for the moon, which keeps the hours the sun does not. */
  moon: number | null;
  /** 0 new, 0.5 full, 1 new again. */
  moonPhase: number;
}

// The browser knows the time zone but not the place. Whether clocks change, and in which season,
// is enough to guess the hemisphere and give winter evenings an early sunset.
const guessLocation = (date: Date) => {
  const january = -new Date(date.getFullYear(), 0, 1).getTimezoneOffset();
  const july = -new Date(date.getFullYear(), 6, 1).getTimezoneOffset();
  const standard = Math.min(january, july);
  const shift = (-date.getTimezoneOffset() - standard) / 60;

  if (january === july) return { latitude: NO_DST_LATITUDE, shift };

  return { latitude: july > january ? MIDDLE_LATITUDE : -MIDDLE_LATITUDE, shift };
};

export const landscapeDaylight = (date: Date) => {
  const { latitude, shift } = guessLocation(date);
  const start = Date.UTC(date.getFullYear(), 0, 0);
  const day = (Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()) - start) / DAY;
  const declination = -TILT * Math.cos(((day + 10) / 365.25) * 2 * Math.PI);
  const angle = Math.acos(
    clamp(-Math.tan((latitude * Math.PI) / 180) * Math.tan(declination), -1, 1),
  );
  const half = (angle / Math.PI) * 12;

  return { sunrise: 12 + shift - half, sunset: 12 + shift + half };
};

export const moonPhaseOf = (timestamp: number) => {
  const months = (timestamp - KNOWN_NEW_MOON) / DAY / SYNODIC_MONTH;

  return months - Math.floor(months);
};

export const landscapeSky = (timestamp: number): LandscapeSky => {
  const date = new Date(timestamp);
  const hour = date.getHours() + date.getMinutes() / 60;
  const { sunrise, sunset } = landscapeDaylight(date);
  const length = sunset - sunrise;
  const sinceSunset = hour > sunset ? hour - sunset : hour + 24 - sunset;
  const daytime = hour >= sunrise && hour <= sunset;
  const twilight = hour > sunrise - TWILIGHT_HOURS && hour < sunset + TWILIGHT_HOURS;

  return {
    hour,
    sunrise,
    sunset,
    sun: twilight ? (hour - sunrise) / length : null,
    moon: daytime ? null : sinceSunset / (24 - length),
    moonPhase: moonPhaseOf(timestamp),
  };
};
