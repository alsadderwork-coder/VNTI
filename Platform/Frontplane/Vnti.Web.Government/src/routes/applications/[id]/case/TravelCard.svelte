<!-- ADR-090: one line for each trip: what the traveller declared, then what this country's own feeds recorded. Nothing is counted or judged. -->
<script lang="ts">
	import { Plane } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail, CaseTravel, TripCheckView } from '#lib/types.js';
	import { page } from '$app/state';
	import { tripReason } from '#lib/cases/trips.js';
	import CasePhoto from '../CasePhoto.svelte';
	import CaseCard from './CaseCard.svelte';

	let { d, trips, travel, fileOf, class: className }: { d: CaseDetail; trips: TripCheckView[]; travel: CaseTravel | null; fileOf: (id: string) => string; class?: string } = $props();
	const { t, f: fmt } = $derived(i18n(page.data.locale));
	type Step = { at: string; day?: boolean; title: string; note: string; state: 'done' | 'open' | 'bad' };
	const journeys = $derived(travel?.journeys ?? trips.map((x) => ({ checkId: x.id as string | null, arrivalDate: x.arrivalDate, records: [] as CaseTravel['journeys'][number]['records'] })));
	const lines = $derived(
		journeys.map((j) => {
			const trip = trips.find((x) => x.id === j.checkId);
			const steps: Step[] = j.records.map((r) => ({
				at: r.at,
				title: t(`case.travel.${r.kind}`),
				note: r.kind === 'booked' ? [r.reference, r.flight, r.until ? t('case.travel.until', { date: fmt.date(r.until) }) : ''].filter(Boolean).join(', ') : (r.place ?? [t('case.travel.airline'), r.flight].filter(Boolean).join(', ')),
				state: r.kind === 'noShow' || r.kind === 'cancelled' ? 'bad' : 'done'
			}));
			if (trip) {
				steps.push({ at: trip.requestedAt, title: t('case.travel.declared'), note: [trip.stayDays ? t('case.trips.stay', { days: trip.stayDays }) : '', trip.identityRechecked ? t('case.trips.identityRechecked') : t('case.trips.identityNotRechecked')].filter(Boolean).join(', '), state: 'done' });
				if (trip.completedAt && (trip.status === 'Clear' || trip.status === 'ActionNeeded')) steps.push({ at: trip.completedAt, title: t(`case.trips.status.${trip.status}`), note: trip.decidedBy ? t('case.trips.decidedBy', { name: trip.decidedBy }) : t('case.travel.automatic'), state: trip.status === 'Clear' ? 'done' : 'bad' });
			}
			if (trip?.status === 'Cancelled') steps.push({ at: trip.completedAt ?? trip.requestedAt, title: t('case.trips.status.Cancelled'), note: '', state: 'bad' });
			steps.sort((a, b) => a.at.localeCompare(b.at));
			if (trip && trip.status !== 'Cancelled' && !j.records.some((r) => r.kind === 'entered')) steps.push({ at: trip.departureDate ?? trip.arrivalDate, day: true, title: trip.departureDate ? t('case.travel.departure') : t('case.trips.date'), note: t('case.travel.arrives', { date: fmt.date(trip.arrivalDate) }), state: 'open' });
			return { j, trip, steps, selfie: (d.photos ?? []).find((p) => p.kind === 'trip' && p.tripCheckId === trip?.id) };
		})
	);
	const last = $derived(journeys.flatMap((j) => j.records).filter((r) => r.kind === 'entered' || r.kind === 'left').sort((a, b) => b.at.localeCompare(a.at))[0]);
	const variant = (s: TripCheckView['status']) => (s === 'Clear' ? 'success' : s === 'ActionNeeded' ? 'destructive' : s === 'AwaitingOfficer' ? 'warning' : 'outline');
</script>

<CaseCard id="travel" icon={Plane} title={t('case.travel')} description={t('case.travel.help')} class={className}>
	{#each lines as { j, trip, steps, selfie } (j.checkId ?? j.arrivalDate)}
		<article class="flex flex-wrap items-center gap-4 rounded-lg border p-3">
			<div class="flex min-w-0 flex-[1_1_16rem] items-center gap-3">
				{#if selfie}<CasePhoto href={fileOf(selfie.id)} name={t('case.photo.trip')} small />{/if}
				<div class="min-w-0">
					<h3 class="text-sm font-semibold">{fmt.date(j.arrivalDate)}{trip?.purpose ? `, ${trip.purpose}` : ''}</h3>
					<p class="text-xs text-muted-foreground">{trip ? [t(`case.trips.mode.${trip.mode}`), trip.carrier, trip.serviceNumber].filter(Boolean).join(', ') : t('case.travel.undeclared')}</p>
					{#if trip}<Badge class="mt-1" variant={variant(trip.status)}>{t(`case.trips.status.${trip.status}`)}</Badge>{/if}
					{#if trip?.reasons.length}<p class="mt-1 text-xs text-muted-foreground">{trip.reasons.map((r) => tripReason(r, t)).join(t('common.listSeparator'))}</p>{/if}
					{#if trip?.decisionNote}<p class="mt-1 text-xs" dir="auto">{trip.decisionNote}</p>{/if}
				</div>
			</div>
			<div class="grid min-w-0 flex-[4_1_30rem] gap-3">
				<ol class="grid grid-cols-[repeat(auto-fit,minmax(min(100%,8.5rem),1fr))] gap-3">
					{#each steps as step, i (i)}
						<li class={['border-t-3 pt-2 text-xs', step.state === 'done' ? 'border-success' : step.state === 'bad' ? 'border-destructive' : 'border-border']}>
							<time datetime={step.at} class="text-muted-foreground">{step.day ? fmt.date(step.at) : fmt.dateTime(step.at)}</time>
							<div class="text-sm font-medium">{step.title}</div>
							<div class="break-words text-muted-foreground"><bdi>{step.note}</bdi></div>
						</li>
					{/each}
				</ol>
				{#if trip}<a class="w-fit text-sm font-medium text-primary hover:underline" href={`/trips/${trip.id}`}>{t(trip.status === 'AwaitingOfficer' ? 'trip.openDecide' : 'trip.open')}</a>{/if}
			</div>
		</article>
	{/each}
	<div class="flex flex-wrap items-center gap-2">
		{#if travel}<Badge variant="secondary">{travel.maxEntries === null ? t('case.travel.entries', { used: travel.entriesUsed }) : t('case.travel.entriesOf', { used: travel.entriesUsed, max: travel.maxEntries })}</Badge>{/if}
		{#if last}<Badge variant="secondary">{t('case.travel.last', { what: t(`case.travel.${last.kind}`), when: fmt.dateTime(last.at) })}</Badge>{/if}
	</div>
	{#if trips.length}<p class="text-xs text-muted-foreground">{t('case.trips.noAnswer')}</p>{/if}
</CaseCard>
