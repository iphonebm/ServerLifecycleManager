export function downloadWorkflow(json) {
	const url = URL.createObjectURL(new Blob([json], { type: 'application/json;charset=utf-8' }));
	try {
		const link = document.createElement('a');
		link.href = url;
		link.download = 'workflow.json';
		document.body.appendChild(link);
		link.click();
		link.remove();
	} finally {
		URL.revokeObjectURL(url);
	}
}
