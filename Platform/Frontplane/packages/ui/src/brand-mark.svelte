<script lang="ts">
	import { cn } from './utils.js';

	/** The VNTI mark (brand/vnti-mark.svg), inline so that it needs no request. Decorative: the name stands beside it. */
	let { class: className }: { class?: string } = $props();
	const id = $props.id();
</script>

<svg viewBox="0 0 512 512" aria-hidden="true" class={cn('size-10 shrink-0', className)}>
	<defs>
		<linearGradient id="{id}-bg" x1="0" y1="0" x2="1" y2="1">
			<stop offset="0" stop-color="#0D2B5E" />
			<stop offset="0.55" stop-color="#1D4ED8" />
			<stop offset="1" stop-color="#0EA5E9" />
		</linearGradient>
	</defs>
	<rect width="512" height="512" rx="116" fill="url(#{id}-bg)" />
	<ellipse cx="256" cy="262" rx="186" ry="86" fill="none" stroke="#FFFFFF" stroke-opacity="0.28" stroke-width="14" transform="rotate(-24 256 262)" />
	<path d="M146 180 L246 356 L374 146" fill="none" stroke="#FFFFFF" stroke-width="56" stroke-linecap="round" stroke-linejoin="round" />
	<circle cx="414" cy="150" r="26" fill="#FBBF24" />
</svg>
