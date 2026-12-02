const savedTheme = localStorage.getItem("server-lifecycle-manager-theme");
document.documentElement.dataset.theme = savedTheme === "light" ? "light" : "dark";

window.serverLifecycleTheme = {
	getPreference: () => localStorage.getItem("server-lifecycle-manager-theme"),
	setPreference: (isDark) => {
		const theme = isDark ? "dark" : "light";
		localStorage.setItem("server-lifecycle-manager-theme", theme);
		document.documentElement.dataset.theme = theme;
	}
};
