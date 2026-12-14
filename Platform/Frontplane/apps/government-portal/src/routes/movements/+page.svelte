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
	import { label, when } from '#lib/index.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const supervisor = $derived(data.account?.role === 'supervisor');
	const variant = (status: string) => (status === 'Established' ? 'destructive' : status === 'Open' ? 'secondary' : 'outline');
</script>

<div class="grid gap-4">
	<div>
		<h1 class="text-2xl font-semibold">Movement compliance</h1>
		<p class="text-sm text-muted-foreground">
			Only border events count. Bookings and airline events explain a discrepancy; they never prove entry or exit. A discrepancy is for review: only an officer can establish a violation.
		</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardHeader>
			<CardTitle>Discrepancies</CardTitle>
			<CardDescription>
				<form method="GET" class="flex gap-2">
					<Select name="status" class="w-40" value={data.status}>
						<option value="Open">Open</option><option value="Dismissed">Dismissed</option><option value="Established">Established</option>
					</Select>
					<Button type="submit" size="sm" variant="outline">Show</Button>
				</form>
			</CardDescription>
		</CardHeader>
		<CardContent>
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">Authorisation</th><th>Kind</th><th>Detail</th><th>Status</th><th>Review</th></tr>
				</thead>
				<tbody>
					{#each data.discrepancies as d (d.id)}
						<tr class="border-t align-top">
							<td class="py-2 font-mono"><a class="underline" href={`/movements?authorisation=${d.authorisationNumber}`}>{d.authorisationNumber}</a></td>
							<td>{label(d.kind)}</td>
							<td class="max-w-md">{d.detail}<div class="text-xs text-muted-foreground">Detected {when(d.detectedAt)}</div></td>
							<td><Badge variant={variant(d.status) as never}>{d.status}</Badge></td>
							<td>
								{#if d.status === 'Open' && supervisor}
									<form method="POST" action="?/review" class="grid gap-2">
										<input type="hidden" name="id" value={d.id} />
										<Select name="outcome" class="w-44">
											<option value="dismiss">Dismiss</option>
											{#if d.kind !== 'ExpectedEntryNotObserved'}<option value="establish">Establish violation</option>{/if}
										</Select>
										<Input name="note" required placeholder="Basis under your rules" class="w-56" />
										<Button type="submit" size="sm" variant="outline">Record review</Button>
									</form>
								{:else if d.reviewedBy}
									<div class="text-xs">{d.reviewNote}</div>
									<div class="text-xs text-muted-foreground">{d.reviewedBy === 'reconciliation' ? 'Resolved by later data' : 'Officer review'}, {when(d.reviewedAt)}</div>
								{/if}
							</td>
						</tr>
					{:else}
						<tr><td colspan="5" class="py-6 text-center text-muted-foreground">No {data.status.toLowerCase()} discrepancies.</td></tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>History by authorisation</CardTitle>
			<CardDescription>Every view is audited under the movement-compliance purpose.</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			<form method="GET" class="flex gap-2">
				<input type="hidden" name="status" value={data.status} />
				<Input name="authorisation" value={data.number} placeholder="Authorisation number" class="w-64" />
				<Button type="submit" size="sm">Open</Button>
			</form>
			{#if data.historyError}<Alert variant="destructive">{data.historyError}</Alert>{/if}
			{#if data.history}
				{@const h = data.history}
				<p class="text-sm">
					Permitted {h.permittedDaysPerStay} days per stay ({h.extensionDays} of them by extension), counted as {label(h.rules.countingRule)}, {h.rules.graceDays} grace days{#if h.rules.maxDaysInWindow}, at most {h.rules.maxDaysInWindow} days in any {h.rules.windowDays}{/if}.
				</p>
				<div>
					<h3 class="mb-1 font-medium">Stays</h3>
					<table class="w-full text-sm">
						<thead class="text-start text-muted-foreground"><tr><th class="py-1">Entry</th><th>Exit</th><th>Days</th></tr></thead>
						<tbody>
							{#each h.stays as s (s.entryEventId)}
								<tr class="border-t"><td class="py-1">{s.entryDate}</td><td>{s.exitDate ?? 'not recorded'}</td><td>{s.open && s.days === 0 ? 'unknown' : s.days}</td></tr>
							{:else}
								<tr><td colspan="3" class="py-2 text-muted-foreground">No stays recorded.</td></tr>
							{/each}
						</tbody>
					</table>
				</div>
				<div>
					<h3 class="mb-1 font-medium">Border events</h3>
					<table class="w-full text-sm">
						<thead class="text-start text-muted-foreground"><tr><th class="py-1">Time</th><th>Direction</th><th>Checkpoint</th><th>Document</th><th>Source event</th><th>State</th></tr></thead>
						<tbody>
							{#each h.borderEvents as e (e.source + e.sourceEventId)}
								<tr class="border-t">
									<td class="py-1">{when(e.eventTime)} <span class="text-xs text-muted-foreground">({e.sourceTimeZone})</span></td>
									<td>{e.direction}</td><td>{e.checkpoint}</td><td class="font-mono">{e.documentReference}</td>
									<td class="font-mono text-xs">{e.sourceEventId}{#if e.correctsSourceEventId}<div class="text-muted-foreground">corrects {e.correctsSourceEventId}</div>{/if}</td>
									<td><Badge variant={e.state === 'Active' ? 'secondary' : 'outline'}>{e.state}</Badge></td>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
				{#if h.bookings.length || h.airlineEvents.length}
					<div class="grid gap-1 text-sm">
						<h3 class="font-medium">Carrier data (explanatory only)</h3>
						{#each h.bookings as b (b.sourceRecordId)}<div>Booking {b.bookingReference}: arrival {b.expectedArrival}{b.inboundFlight ? ` on ${b.inboundFlight}` : ''}</div>{/each}
						{#each h.airlineEvents as a, i (i)}<div>{a.flight}: {label(a.eventType)} {when(a.eventTime)}</div>{/each}
					</div>
				{/if}
				{#if supervisor}
					<form method="POST" action="?/extend" class="flex flex-wrap items-end gap-2 border-t pt-3">
						<input type="hidden" name="id" value={h.authorisationId} />
						<input type="hidden" name="number" value={h.authorisationNumber} />
						<Input name="days" type="number" min="1" max="180" required placeholder="Extra days" class="w-28" />
						<Input name="reason" required placeholder="Reason for the extension" class="w-64" />
						<Button type="submit" size="sm" variant="outline">Grant stay extension</Button>
					</form>
				{/if}
			{/if}
		</CardContent>
	</Card>
</div>
