<!--
	ADR-079 (Ahmad 25 December 2026): the picture of the photo page of a passport without a chip, uploaded or taken with
	the phone's camera. It is sent with the caller's form. A picture over the limit is made smaller in the browser first.
-->
<script lang="ts">
	import { Info } from '@lucide/svelte';
	import DocumentViewer from '@vnti/ui/document-viewer.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import { MAX_PAGE_BYTES } from './documents.js';

	let { href = null, t }: { /** The picture already sent, when there is one. */ href?: string | null; t: (key: string, values?: Record<string, string | number>) => string } = $props();

	/** The longest side after making a picture smaller: about 480 dots per inch on a passport page of 125 mm. */
	const LONGEST = 2400;

	async function fit(input: HTMLInputElement) {
		const file = input.files?.[0];
		if (!file || file.size <= MAX_PAGE_BYTES || !file.type.startsWith('image/')) return;
		try {
			const picture = await createImageBitmap(file);
			const scale = Math.min(1, LONGEST / Math.max(picture.width, picture.height));
			const canvas = document.createElement('canvas');
			canvas.width = Math.round(picture.width * scale);
			canvas.height = Math.round(picture.height * scale);
			canvas.getContext('2d')?.drawImage(picture, 0, 0, canvas.width, canvas.height);
			const smaller = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.9));
			if (!smaller || input.files?.[0] !== file) return;
			const chosen = new DataTransfer();
			chosen.items.add(new File([smaller], 'passport.jpg', { type: 'image/jpeg' }));
			input.files = chosen.files;
		} catch {
			// Not a picture this browser can read: the server says what is accepted.
		}
	}
</script>

<div class="grid gap-3 rounded-lg border bg-muted/40 p-3">
	<Label>{t('profile.passport.page')}
		<Input type="file" name="passportPage" accept="image/jpeg,image/png" required={!href} onchange={(e: Event) => fit(e.currentTarget as HTMLInputElement)} />
	</Label>
	{#if href}<div><DocumentViewer {href} name={t('profile.passport.page')} mediaType="image/jpeg" {t} /></div>{/if}
	<p class="flex items-start gap-1.5 text-xs text-muted-foreground"><Info class="mt-0.5 size-3.5 shrink-0" />{t('profile.passport.pageHelp')}</p>
</div>
