<script lang="ts">
	import { CalendarClock, Footprints, History, Search } from '@lucide/svelte';
	import FilterLinks from '@vnti/ui/filter-links.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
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
	// The discrepancy under review and the stay extension, each in a dialog.
	let review = $state<{ id: string; number: string; kind: string } | null>(null);
	let extending = $state(false);
	const variant = (status: string) => (status === 'Established' ? 'destructive' : status === 'Open' ? 'secondary' : 'outline');
</script>

<div class="grid gap-4">
	<PageHeader title={t('mov.title')} subtitle={t('mov.description')} icon={Footprints} />
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardHeader icon={CalendarClock}><CardTitle>{t('mov.discrepancies')}</CardTitle></CardHeader>
		<CardContent class="grid gap-4">
			<FilterLinks label={t('apps.status')} items={['Open', 'Dismissed', 'Established'].map((s) => ({ label: status(s), href: `?status=${s}`, active: data.status === s }))} />
			<Table columns={[t('mov.authorisation'), t('mov.kind'), t('mov.detail'), t('apps.status'), { label: t('mov.review'), actions: data.status === 'Open' }]}>
					{#each data.discrepancies as d (d.id)}
						<tr>
							<td class="font-mono"><a class="text-primary hover:underline" href={`/movements?authorisation=${d.authorisationNumber}`}>{d.authorisationNumber}</a></td>
							<td>{status(d.kind)}</td>
							<td class="md:max-w-md"><span>{d.detail}</span><div class="text-xs text-muted-foreground">{t('mov.detected', { when: when(d.detectedAt) })}</div></td>
							<td><Badge variant={variant(d.status) as never}>{status(d.status)}</Badge></td>
							<td class={d.status === 'Open' ? 'actions' : ''}>
								{#if d.status === 'Open' && supervisor}
									<div class="flex"><Button size="sm" variant="outline" onclick={() => (review = { id: d.id, number: d.authorisationNumber, kind: d.kind })}>{t('mov.recordReview')}</Button></div>
								{:else if d.reviewedBy}
									<div class="text-xs">{d.reviewNote}</div>
									<div class="text-xs text-muted-foreground">{d.reviewedBy === 'reconciliation' ? t('mov.resolvedByData') : t('mov.officerReview')}, {when(d.reviewedAt)}</div>
								{/if}
							</td>
						</tr>
					{:else}
						<tr><td colspan="5" class="py-10 text-center text-muted-foreground">{t('mov.none')}</td></tr>
					{/each}
			</Table>
		</CardContent>
	</Card>

	<Card>
		<CardHeader icon={History}>
			<CardTitle>{t('mov.history')}</CardTitle>
			<CardDescription>{t('mov.history.description')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			<form method="GET" class="grid items-end gap-3 sm:grid-cols-[minmax(0,20rem)_auto] sm:justify-start">
				<input type="hidden" name="status" value={data.status} />
				<Label>{t('mov.number')}<Input name="authorisation" value={data.number} /></Label>
				<Button type="submit"><Search />{t('common.open')}</Button>
			</form>
			{#if data.historyError}<Alert variant="destructive">{data.historyError}</Alert>{/if}
			{#if data.history}
				{@const h = data.history}
				<p class="text-sm">
					{t('mov.rules', { days: h.permittedDaysPerStay, extension: h.extensionDays, rule: status(h.rules.countingRule), grace: h.rules.graceDays })}{#if h.rules.maxDaysInWindow} {t('mov.window', { max: h.rules.maxDaysInWindow, window: h.rules.windowDays ?? '' })}{/if}
				</p>
				<div>
					<h3 class="mb-1 font-medium">{t('mov.stays')}</h3>
					<Table columns={[t('mov.entry'), t('mov.exit'), { label: t('mov.days'), end: true }]}>
							{#each h.stays as s (s.entryEventId)}
								<tr><td>{s.entryDate}</td><td>{s.exitDate ?? t('mov.notRecorded')}</td><td class="end">{s.open && s.days === 0 ? t('mov.unknown') : s.days}</td></tr>
							{:else}
								<tr><td colspan="3" class="text-muted-foreground">{t('mov.noStays')}</td></tr>
							{/each}
					</Table>
				</div>
				<div>
					<h3 class="mb-1 font-medium">{t('mov.borderEvents')}</h3>
					<Table columns={[t('mov.time'), t('mov.direction'), t('mov.checkpoint'), t('case.document'), t('mov.sourceEvent'), t('mov.state')]}>
							{#each h.borderEvents as e (e.source + e.sourceEventId)}
								<tr>
									<td>{when(e.eventTime)} <span class="text-xs font-normal text-muted-foreground">({e.sourceTimeZone})</span></td>
									<td>{status(e.direction)}</td><td>{e.checkpoint}</td><td class="font-mono">{e.documentReference}</td>
									<td class="font-mono text-xs"><span>{e.sourceEventId}</span>{#if e.correctsSourceEventId}<div class="text-muted-foreground">{t('mov.corrects', { id: e.correctsSourceEventId })}</div>{/if}</td>
									<td><Badge variant={e.state === 'Active' ? 'secondary' : 'outline'}>{status(e.state)}</Badge></td>
								</tr>
							{/each}
					</Table>
				</div>
				{#if h.bookings.length || h.airlineEvents.length}
					<div class="grid gap-1 text-sm">
						<h3 class="font-medium">{t('mov.carrier')}</h3>
						{#each h.bookings as b (b.sourceRecordId)}<div>{t('mov.booking', { reference: b.bookingReference, arrival: b.expectedArrival })}{b.inboundFlight ? ` (${b.inboundFlight})` : ''}</div>{/each}
						{#each h.airlineEvents as a, i (i)}<div>{a.flight}: {status(a.eventType)} {when(a.eventTime)}</div>{/each}
					</div>
				{/if}
				{#if supervisor}
					<div class="border-t pt-4"><Button variant="outline" onclick={() => (extending = true)}>{t('mov.grantExtension')}</Button></div>
					<FormDialog bind:open={extending} title={t('mov.grantExtension')} description={h.authorisationNumber} action="?/extend" hidden={{ id: h.authorisationId, number: h.authorisationNumber }} submitLabel={t('mov.grantExtension')} cancelLabel={t('ui.cancel')}>
						<Label>{t('mov.extraDays')}<Input name="days" type="number" min="1" max="180" required /></Label>
						<Label>{t('mov.extensionReason')}<Textarea name="reason" required rows={3} /></Label>
					</FormDialog>
				{/if}
			{/if}
		</CardContent>
	</Card>
</div>

<FormDialog bind:open={() => review !== null, (v) => !v && (review = null)} title={t('mov.recordReview')} description={review ? `${review.number} · ${status(review.kind)}` : ''} action="?/review" hidden={{ id: review?.id }} submitLabel={t('mov.recordReview')} cancelLabel={t('ui.cancel')}>
	<Label>{t('mov.review')}
		<Select name="outcome">
			<option value="dismiss">{t('mov.dismiss')}</option>
			{#if review?.kind !== 'ExpectedEntryNotObserved'}<option value="establish">{t('mov.establish')}</option>{/if}
		</Select>
	</Label>
	<Label>{t('mov.basis')}<Textarea name="note" required rows={3} /></Label>
</FormDialog>
