import type { TripView } from '#lib/types.js';

/** ADR-098: a trip is past once its day of arrival is over, or when it was cancelled; the day is the traveller's own. */
export const isPast = (trip: TripView, today: string) => trip.status === 'cancelled' || trip.arrivalDate < today;

/** The coming trips, the nearest first, and the past ones, the latest first. */
export function sortTrips(trips: TripView[], today: string): { upcoming: TripView[]; past: TripView[] } {
	const upcoming = trips.filter((trip) => !isPast(trip, today)).sort((a, b) => a.arrivalDate.localeCompare(b.arrivalDate));
	const past = trips.filter((trip) => isPast(trip, today)).sort((a, b) => b.arrivalDate.localeCompare(a.arrivalDate));
	return { upcoming, past };
}

/** The last day of the stay: the day of arrival and the days the traveller stays. */
export const staysUntil = (trip: Pick<TripView, 'arrivalDate' | 'stayDays'>) =>
	trip.stayDays ? new Date(Date.parse(trip.arrivalDate) + trip.stayDays * 86_400_000).toISOString().slice(0, 10) : trip.arrivalDate;
