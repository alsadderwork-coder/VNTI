<script lang="ts">
	import { Bell, CheckCheck } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt } = $derived(i18n(page.data.locale));
</script>

<div class="space-y-4">
	<PageHeader title={t('sn.title')} subtitle={t('sn.subtitle')} icon={Bell}>
		{#snippet actions()}
			{#if data.notifications.unread > 0}
				<form method="POST" action="?/readAll"><Button type="submit" size="sm" variant="outline"><CheckCheck class="size-4" />{t('sn.readAll')}</Button></form>
			{/if}
		{/snippet}
	</PageHeader>

	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}

	{#if data.notifications.items.length === 0}
		<EmptyState title={t('sn.empty')} description={t('sn.emptyHelp')} />
	{:else}
		<Card>
			<CardContent class="divide-y p-0">
				{#each data.notifications.items as n (n.id)}
					<form method="POST" action="?/open" class="flex items-start gap-3 p-4">
						<input type="hidden" name="id" value={n.id} />
						<input type="hidden" name="applicationId" value={n.applicationId ?? ''} />
						<span class={['mt-1.5 size-2 shrink-0 rounded-full', n.readAt ? 'bg-transparent' : 'bg-primary']} aria-hidden="true"></span>
						<div class="min-w-0 flex-1 space-y-1">
							<p class={n.readAt ? 'text-muted-foreground' : 'font-medium'}>{n.message}</p>
							<p class="text-xs text-muted-foreground">
								{#if n.applicationNumber}<span class="font-mono" dir="ltr">{n.applicationNumber}</span> · {/if}{fmt.dateTime(n.createdAt)}
								{#if !n.readAt}<Badge variant="secondary" class="ms-2">{t('sn.new')}</Badge>{/if}
							</p>
						</div>
						<Button type="submit" size="sm" variant="ghost">{n.applicationId ? t('sn.openCase') : t('sn.markRead')}</Button>
					</form>
				{/each}
			</CardContent>
		</Card>
	{/if}
</div>
