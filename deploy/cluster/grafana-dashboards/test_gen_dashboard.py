import json
import pathlib
import re
import unittest

DASHBOARD = pathlib.Path(__file__).resolve().parent / "shubcord.json"


def expressions(title):
    panels = json.loads(DASHBOARD.read_text(encoding="utf-8"))["panels"]
    panel = next(panel for panel in panels if panel.get("title") == title)
    return [target["expr"] for target in panel["targets"]]


def gauge_value(expr, replicas):
    match = re.fullmatch(r"(max|sum) by \(namespace\) \((\w+)\)", expr)
    assert match, f"unexpected gauge expression: {expr}"
    operation = match.group(1)
    return max(replicas) if operation == "max" else sum(replicas)


class DashboardReplicaCheck(unittest.TestCase):
    def test_business_gauges_do_not_double_with_two_replicas(self):
        exprs = expressions("Всего пользователей, серверов, каналов и сообщений")

        self.assertEqual(len(exprs), 5)
        for expr in exprs:
            self.assertEqual(gauge_value(expr, [1, 1]), 1, expr)

    def test_outbox_gauges_do_not_double_with_two_replicas(self):
        titles = (
            "Задач в outbox: порог 1000",
            "Возраст старейшего события в outbox: порог 30 с",
        )

        for title in titles:
            for expr in expressions(title):
                self.assertEqual(gauge_value(expr, [20, 20]), 20, expr)

    def test_realtime_http_panels_count_only_client_routes(self):
        titles = (
            "HTTP realtime: запросы в секунду",
            "HTTP realtime: доля ответов 5xx",
            "HTTP realtime: время ответа, p95",
        )

        for title in titles:
            for expr in expressions(title):
                self.assertIn('http_route=~"/hub(/ticket)?"', expr, title)


if __name__ == "__main__":
    unittest.main()
