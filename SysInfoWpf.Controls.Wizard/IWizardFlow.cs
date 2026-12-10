using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SysInfoWpf.Services.Wizard;

namespace SysInfoWpf.Controls.Wizard;

public interface IWizardFlow
{
	(string Vi, string En) Title { get; }

	PickMode Mode { get; }

	IReadOnlyList<ChipItem> Chips { get; }

	Task<IReadOnlyList<PickCardItem>> LoadAsync(CancellationToken ct);

	bool Matches(PickCardItem item, string chipKey, string search);

	string PrimaryText(int selected);

	void BuildReview(ReviewPage page, IReadOnlyList<PickCardItem> picked);

	Task RunAsync(IReadOnlyList<PickCardItem> picked, IProgress<WizardItemState> progress, CancellationToken ct);
}
