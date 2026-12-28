import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../network/api_client.dart';

final _money = NumberFormat.currency(symbol: 'R ', decimalDigits: 2);
final _dates = DateFormat('d MMM y');
final _times = DateFormat('d MMM, HH:mm');

/// What may be shown to a user. Anything that is not an API message stays out of the UI.
String errorText(Object error) => error is ApiException ? '$error' : 'Something went wrong. Please try again.';

String money(double value) => _money.format(value);
String date(DateTime value) => _dates.format(value);
String dateTime(DateTime value) => _times.format(value);

/// Scrolling page body with a readable maximum width.
class PageBody extends StatelessWidget {
  const PageBody({super.key, required this.children, this.title, this.actions = const [], this.maxWidth = 900});

  final String? title;
  final List<Widget> actions;
  final List<Widget> children;
  final double maxWidth;

  @override
  Widget build(BuildContext context) {
    return Align(
      alignment: Alignment.topCenter,
      child: ConstrainedBox(
        constraints: BoxConstraints(maxWidth: maxWidth),
        child: ListView(
          padding: EdgeInsets.all(MediaQuery.sizeOf(context).width >= 600 ? 28 : 16),
          children: [
            if (title != null) ...[
              Wrap(
                alignment: WrapAlignment.spaceBetween,
                crossAxisAlignment: WrapCrossAlignment.center,
                spacing: 12,
                runSpacing: 8,
                children: [
                  Semantics(
                    header: true,
                    child: Text(title!, style: Theme.of(context).textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.w800)),
                  ),
                  if (actions.isNotEmpty) Wrap(spacing: 8, runSpacing: 8, children: actions),
                ],
              ),
              const SizedBox(height: 16),
            ],
            ...children,
          ],
        ),
      ),
    );
  }
}

/// Loading, failure (with retry) and data states for one request.
class AsyncView<T> extends StatelessWidget {
  const AsyncView({super.key, required this.value, required this.onRetry, required this.data});

  final AsyncValue<T> value;
  final VoidCallback onRetry;
  final Widget Function(T) data;

  @override
  Widget build(BuildContext context) {
    return value.when(
      skipLoadingOnReload: true,
      data: data,
      loading: () => const Padding(padding: EdgeInsets.all(32), child: Center(child: CircularProgressIndicator())),
      error: (error, _) => EmptyState(
        icon: Icons.cloud_off_outlined,
        title: 'Could not load this',
        message: errorText(error),
        action: FilledButton(onPressed: onRetry, child: const Text('Try again')),
      ),
    );
  }
}

class EmptyState extends StatelessWidget {
  const EmptyState({super.key, required this.icon, required this.title, this.message, this.action});

  final IconData icon;
  final String title;
  final String? message;
  final Widget? action;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 32, horizontal: 16),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, size: 42, color: Theme.of(context).colorScheme.primary),
          const SizedBox(height: 12),
          Text(title, textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
          if (message != null) ...[const SizedBox(height: 6), Text(message!, textAlign: TextAlign.center)],
          if (action != null) ...[const SizedBox(height: 16), action!],
        ],
      ),
    );
  }
}

class StatusBadge extends StatelessWidget {
  const StatusBadge(this.status, {super.key});

  final String status;

  static const _labels = {
    'InProgress': 'In progress',
    'AwaitingProof': 'Awaiting proof',
    'PendingReview': 'Pending review',
  };

  @override
  Widget build(BuildContext context) {
    final tone = switch (status) {
      'Verified' || 'Accepted' || 'Resolved' || 'Approved' || 'Active' => KiteTone.success,
      'Pending' || 'Draft' || 'New' || 'Open' || 'AwaitingProof' || 'PendingReview' => KiteTone.warning,
      'Rejected' || 'Suspended' || 'Declined' || 'Expired' || 'Deleted' || 'Archived' => KiteTone.danger,
      'Sent' || 'Quoted' || 'InProgress' => KiteTone.info,
      _ => KiteTone.neutral,
    };
    return KiteBadge(_labels[status] ?? status, tone: tone);
  }
}

void showMessage(BuildContext context, String message) =>
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));

/// Runs a request from a button, reporting failures. Returns whether it succeeded.
Future<bool> attempt(BuildContext context, Future<void> Function() action, {String? success}) async {
  try {
    await action();
    if (success != null && context.mounted) showMessage(context, success);
    return true;
  } catch (error) {
    if (context.mounted) showMessage(context, errorText(error));
    return false;
  }
}

/// Asks before a consequential action.
Future<bool> confirmAction(BuildContext context, {required String title, required String message, required String confirm}) async {
  final confirmed = await showDialog<bool>(
    context: context,
    builder: (dialog) => AlertDialog(
      title: Text(title),
      content: Text(message),
      actions: [
        TextButton(onPressed: () => Navigator.of(dialog).pop(false), child: const Text('Cancel')),
        FilledButton(onPressed: () => Navigator.of(dialog).pop(true), child: Text(confirm)),
      ],
    ),
  );
  return confirmed == true;
}

/// Previous and next controls; hidden when everything fits on one page.
class Pager extends StatelessWidget {
  const Pager({super.key, required this.page, required this.hasMore, required this.onPage});

  final int page;
  final bool hasMore;
  final ValueChanged<int> onPage;

  @override
  Widget build(BuildContext context) {
    if (page == 1 && !hasMore) return const SizedBox.shrink();
    return Row(
      mainAxisAlignment: MainAxisAlignment.center,
      children: [
        TextButton(onPressed: page > 1 ? () => onPage(page - 1) : null, child: const Text('Previous')),
        Text('Page $page'),
        TextButton(onPressed: hasMore ? () => onPage(page + 1) : null, child: const Text('Next')),
      ],
    );
  }
}

/// A button that shows progress and ignores repeat taps while its request runs.
class BusyButton extends StatefulWidget {
  const BusyButton({super.key, required this.label, required this.onPressed, this.icon, this.tonal = false});

  final String label;
  final IconData? icon;
  final Future<void> Function()? onPressed;
  final bool tonal;

  @override
  State<BusyButton> createState() => _BusyButtonState();
}

class _BusyButtonState extends State<BusyButton> {
  bool _busy = false;

  Future<void> _run() async {
    setState(() => _busy = true);
    try {
      await widget.onPressed!();
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final onPressed = _busy || widget.onPressed == null ? null : _run;
    final icon = _busy
        ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
        : widget.icon == null
            ? null
            : Icon(widget.icon, size: 18);
    return widget.tonal
        ? FilledButton.tonalIcon(onPressed: onPressed, icon: icon, label: Text(widget.label))
        : FilledButton.icon(onPressed: onPressed, icon: icon, label: Text(widget.label));
  }
}
