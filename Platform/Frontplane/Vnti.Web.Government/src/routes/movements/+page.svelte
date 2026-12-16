<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const supervisor = $derived(data.account?.role === 'supervisor');
	const variant = (status: string) => (status === 'Established' ? 'destructive' : status === 'Open' ? 'secondary' : 'outline');
</script>

<div class="grid gap-4">
	<div>
		<h1 class="text-2xl font-semibold">{t('mov.title')}</h1>
		<p class="text-sm text-muted-foreground">{t('mov.description')}</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardHeader>
			<CardTitle>{t('mov.discrepancies')}</CardTitle>
			<CardDescription>
				<form method="GET" class="flex gap-2">
					<Select name="status" class="w-40" value={data.status}>
						<option value="Open">{status('Open')}</option><option value="Dismissed">{status('Dismissed')}</option><option value="Established">{status('Established')}</option>
					</Select>
					<Button type="submit" size="sm" variant="outline">{t('common.show')}</Button>
				</form>
			</CardDescription>
		</CardHeader>
		<CardContent>
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">{t('mov.authorisation')}</th><th>{t('mov.kind')}</th><th>{t('mov.detail')}</th><th>{t('apps.status')}</th><th>{t('mov.review')}</th></tr>
				</thead>
				<tbody>
					{#each data.discrepancies as d (d.id)}
						<tr class="border-t align-top">
							<td class="py-2 font-mono"><a class="underline" href={`/movements?authorisation=${d.authorisationNumber}`}>{d.authorisationNumber}</a></td>
							<td>{status(d.kind)}</td>
							<td class="max-w-md">{d.detail}<div class="text-xs text-muted-foreground">{t('mov.detected', { when: when(d.detectedAt) })}</div></td>
							<td><Badge variant={variant(d.status) as never}>{status(d.status)}</Badge></td>
							<td>
								{#if d.status === 'Open' && supervisor}
									<form method="POST" action="?/review" class="grid gap-2">
										<input type="hidden" name="id" value={d.id} />
										<Select name="outcome" class="w-44">
											<option value="dismiss">{t('mov.dismiss')}</option>
											{#if d.kind !== 'ExpectedEntryNotObserved'}<option value="establish">{t('mov.establish')}</option>{/if}
										</Select>
										<Input name="note" required placeholder={t('mov.basis')} class="w-56" />
										<Button type="submit" size="sm" variant="outline">{t('mov.recordReview')}</Button>
									</form>
								{:else if d.reviewedBy}
									<div class="text-xs">{d.reviewNote}</div>
									<div class="text-xs text-muted-foreground">{d.reviewedBy === 'reconciliation' ? t('mov.resolvedByData') : t('mov.officerReview')}, {when(d.reviewedAt)}</div>
								{/if}
							</td>
						</tr>
					{:else}
						<tr><td colspan="5" class="py-6 text-center text-muted-foreground">{t('mov.none')}</td></tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>{t('mov.history')}</CardTitle>
			<CardDescription>{t('mov.history.description')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			<form method="GET" class="flex gap-2">
				<input type="hidden" name="status" value={data.status} />
				<Input name="authorisation" value={data.number} placeholder={t('mov.number')} class="w-64" />
				<Button type="submit" size="sm">{t('common.open')}</Button>
			</form>
			{#if data.historyError}<Alert variant="destructive">{data.historyError}</Alert>{/if}
			{#if data.history}
				{@const h = data.history}
				<p class="text-sm">
					{t('mov.rules', { days: h.permittedDaysPerStay, extension: h.extensionDays, rule: status(h.rules.countingRule), grace: h.rules.graceDays })}{#if h.rules.maxDaysInWindow} {t('mov.window', { max: h.rules.maxDaysInWindow, window: h.rules.windowDays ?? '' })}{/if}
				</p>
				<div>
					<h3 class="mb-1 font-medium">{t('mov.stays')}</h3>
					<table class="w-full text-sm">
						<thead class="text-start text-muted-foreground"><tr><th class="py-1">{t('mov.entry')}</th><th>{t('mov.exit')}</th><th>{t('mov.days')}</th></tr></thead>
						<tbody>
							{#each h.stays as s (s.entryEventId)}
								<tr class="border-t"><td class="py-1">{s.entryDate}</td><td>{s.exitDate ?? t('mov.notRecorded')}</td><td>{s.open && s.days === 0 ? t('mov.unknown') : s.days}</td></tr>
							{:else}
								<tr><td colspan="3" class="py-2 text-muted-foreground">{t('mov.noStays')}</td></tr>
							{/each}
						</tbody>
					</table>
				</div>
				<div>
					<h3 class="mb-1 font-medium">{t('mov.borderEvents')}</h3>
					<table class="w-full text-sm">
						<thead class="text-start text-muted-foreground"><tr><th class="py-1">{t('mov.time')}</th><th>{t('mov.direction')}</th><th>{t('mov.checkpoint')}</th><th>{t('case.document')}</th><th>{t('mov.sourceEvent')}</th><th>{t('mov.state')}</th></tr></thead>
						<tbody>
							{#each h.borderEvents as e (e.source + e.sourceEventId)}
								<tr class="border-t">
									<td class="py-1">{when(e.eventTime)} <span class="text-xs text-muted-foreground">({e.sourceTimeZone})</span></td>
									<td>{status(e.direction)}</td><td>{e.checkpoint}</td><td class="font-mono">{e.documentReference}</td>
									<td class="font-mono text-xs">{e.sourceEventId}{#if e.correctsSourceEventId}<div class="text-muted-foreground">{t('mov.corrects', { id: e.correctsSourceEventId })}</div>{/if}</td>
									<td><Badge variant={e.state === 'Active' ? 'secondary' : 'outline'}>{status(e.state)}</Badge></td>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
				{#if h.bookings.length || h.airlineEvents.length}
					<div class="grid gap-1 text-sm">
						<h3 class="font-medium">{t('mov.carrier')}</h3>
						{#each h.bookings as b (b.sourceRecordId)}<div>{t('mov.booking', { reference: b.bookingReference, arrival: b.expectedArrival })}{b.inboundFlight ? ` (${b.inboundFlight})` : ''}</div>{/each}
						{#each h.airlineEvents as a, i (i)}<div>{a.flight}: {status(a.eventType)} {when(a.eventTime)}</div>{/each}
					</div>
				{/if}
				{#if supervisor}
					<form method="POST" action="?/extend" class="flex flex-wrap items-end gap-2 border-t pt-3">
						<input type="hidden" name="id" value={h.authorisationId} />
						<input type="hidden" name="number" value={h.authorisationNumber} />
						<Input name="days" type="number" min="1" max="180" required placeholder={t('mov.extraDays')} class="w-28" />
						<Input name="reason" required placeholder={t('mov.extensionReason')} class="w-64" />
						<Button type="submit" size="sm" variant="outline">{t('mov.grantExtension')}</Button>
					</form>
				{/if}
			{/if}
		</CardContent>
	</Card>
</div>
