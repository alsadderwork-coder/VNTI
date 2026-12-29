<script lang="ts">
	import { Plane, UserRound } from '@lucide/svelte';
	import DocumentViewer from '@vnti/ui/document-viewer.svelte';
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import DateRange from '#lib/DateRange.svelte';
	import Pager from '#lib/Pager.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	const variant = (s: string) => (s === 'Clear' ? 'success' : s === 'ActionNeeded' ? 'destructive' : s === 'NoAnswerInTime' || s === 'WaitingEntryRight' ? 'outline' : 'warning') as never;
	const tabHref = (tab: string) => `/trips?tab=${tab}`;
</script>

<!-- ADR-076: the photo is loaded only when the officer opens it, because every opening is audited. -->
{#snippet photo(href: string | null, name: string)}
	{#if href}<DocumentViewer {href} {name} mediaType="image/jpeg" {t} size="icon" class="size-9 rounded-full p-0"><UserRound /></DocumentViewer>{:else}<span class="text-muted-foreground">-</span>{/if}
{/snippet}

<div class="grid gap-4">
	<PageHeader title={t('nav.trips')} subtitle={t('trips.description')} icon={Plane} />

	{#if data.tabs.incoming && data.tabs.ours}
		<nav class="inline-flex w-fit items-center gap-1 rounded-lg border bg-card p-1 text-sm" aria-label={t('nav.trips')}>
			{#each [['in', t('trips.tab.in')], ['ours', t('trips.tab.ours')]] as [value, label] (value)}
				<a href={tabHref(value)} class="rounded-md px-3 py-1.5 font-medium {data.tab === value ? 'bg-primary/10 text-primary' : 'text-muted-foreground hover:text-foreground'}" aria-current={data.tab === value ? 'page' : undefined}>{label}</a>
			{/each}
		</nav>
	{/if}
	<p class="text-sm text-muted-foreground">{data.tab === 'in' ? t('trips.in.help') : t('trips.ours.help')}</p>

	<FilterCard submitLabel={t('ui.search')} resetLabel={t('ui.reset')} resetHref={tabHref(data.tab)}>
		<input type="hidden" name="tab" value={data.tab} />
		<DateRange range={data.range} />
		<Label>{t('apps.status')}<Select name="status" value={data.status}>
			<option value="">{t('apps.all')}</option>
			{#each ['Checking', 'Clear', 'ActionNeeded', 'NoAnswerInTime', ...(data.tab === 'ours' ? ['WaitingEntryRight'] : [])] as s (s)}<option value={s}>{t(`trips.status.${s}`)}</option>{/each}
		</Select></Label>
		{#if data.tab === 'ours'}<Label>{t('trips.destination')}<Input name="destination" value={data.destination} maxlength={2} placeholder="JM" /></Label>{/if}
	</FilterCard>

	{#if data.tab === 'in'}
		{#if data.arriving.length === 0}
			<EmptyState title={t('trips.none')} icon={Plane} />
		{:else}
			<Table columns={[t('trips.photo'), t('trips.traveller'), t('trips.arrival'), t('trips.travel'), t('trips.purpose'), t('apps.status'), t('trips.requested')]}>
				{#each data.arriving as trip (trip.id)}
					<tr>
						<td>{@render photo(trip.photoId ? `/applications/${trip.applicationId}/attachments/${trip.photoId}` : null, trip.applicantName || trip.applicationNumber)}</td>
						<td><a class="font-medium text-primary underline-offset-4 hover:underline" href={`/applications/${trip.applicationId}`}><bdi>{trip.applicantName || trip.applicationNumber}</bdi></a><div class="font-mono text-xs text-muted-foreground">{trip.applicationNumber} · {trip.nationality}</div></td>
						<td dir="ltr">{trip.arrivalDate}</td>
						<td>{t(`case.trips.mode.${trip.mode}` as never)}{trip.serviceNumber ? ` · ${trip.serviceNumber}` : ''}{trip.carrier ? ` · ${trip.carrier}` : ''}</td>
						<td>{trip.purpose ?? '-'}{trip.stayDays ? ` · ${t('case.trips.stay', { days: trip.stayDays })}` : ''}</td>
						<td><Badge variant={variant(trip.status)}>{t(`trips.status.${trip.status}`)}</Badge>{#if trip.awaitingOfficer}<div class="mt-1 text-xs text-muted-foreground">{t('trips.awaitingOfficer')}</div>{/if}</td>
						<td class="text-xs text-muted-foreground">{f.dateTime(trip.requestedAt)}</td>
					</tr>
				{/each}
			</Table>
		{/if}
	{:else if data.travellers.length === 0}
		<EmptyState title={t('trips.none')} icon={Plane} />
	{:else}
		<Table columns={[t('trips.photo'), t('trips.traveller'), t('trips.destination'), t('trips.arrival'), t('apps.status'), t('trips.requested')]}>
			{#each data.travellers as trip (trip.id)}
				<tr>
					<td>{@render photo(trip.hasPhoto ? `/trips/${trip.id}/photo` : null, trip.travellerName ?? t('trips.traveller'))}</td>
					<td><bdi>{trip.travellerName ?? '-'}</bdi></td>
					<td>{trip.destination}</td>
					<td dir="ltr">{trip.arrivalDate}</td>
					<td><Badge variant={variant(trip.status)}>{t(`trips.status.${trip.status}`)}</Badge></td>
					<td class="text-xs text-muted-foreground">{f.dateTime(trip.requestedAt)}</td>
				</tr>
			{/each}
		</Table>
	{/if}
	<Pager page={data.paging.page} size={data.paging.size} total={data.paging.total} />
</div>
